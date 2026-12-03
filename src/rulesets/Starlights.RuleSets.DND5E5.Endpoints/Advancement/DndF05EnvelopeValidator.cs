using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.DndNumericDecisionResponse;
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.DndPartialResults;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

// Validate the composed response, not an earlier partial projection. A failure is
// never replaced with an empty result or a supposedly current stale result.
internal static class DndF05EnvelopeValidator
{
    internal static void Validate(DndF05BuildResponse envelope)
    {
        Require(envelope is not null);
        ValidateRequiredGraph(envelope);
        var build = envelope.Build;
        var partial = envelope.PartialResults;
        var advancement = envelope.Advancement;
        Require(build.Revision >= 0 && (build.AcceptedRevision is null
            || build.AcceptedRevision > 0 && build.AcceptedRevision <= build.Revision));
        Require(partial.CalculationRevision == build.Revision
            && build.Status == (partial.CalculationStatus switch
            {
                ProcessingStatus.Ready => "ready",
                ProcessingStatus.Pending => "pending",
                ProcessingStatus.Failed => "failed",
                _ => null
            }));
        var ready = partial.CalculationStatus == ProcessingStatus.Ready;
        Require(Enum.IsDefined(partial.CalculationStatus));
        Require(ready == (partial.Statistics is not null) && ready == (partial.Entries is not null));
        Require(!build.SheetReady || ready && build.Sheet is not null);
        Require(build.SheetReady || build.Sheet is null);
        var weaponPin = build.Content.PackVersion is "1.2.0" or "1.3.0";
        var sensePin = build.Content.PackId == "srd-5.2.1-f05" && build.Content.PackVersion == "1.3.0";
        Require((ready && sensePin) == (partial.FeatSenses is not null));
        if (partial.FeatSenses is { } senses)
        {
            Require(Unique(senses.Select(sense => (sense.EffectId, sense.Sources.FirstOrDefault()))));
            foreach (var sense in senses)
            {
                Require(sense.EffectId == "truesight" && sense.Kind == SenseKind.Truesight
                    && Enum.IsDefined(sense.State) && sense.Sources.Count == 1
                    && !string.IsNullOrWhiteSpace(sense.Sources[0]));
                Require(sense.State == ResultState.Resolved
                    ? sense.RangeFeet == 60 && sense.Issues.Count == 0
                    : sense.RangeFeet is null && sense.Issues.Count > 0);
            }
            if (senses.Count > 0)
            {
                Require(!build.SheetReady && build.Sheet is null
                    && build.ReadinessIssues.Any(issue => issue.Code == "sense.sheet-projection-unavailable"));
            }
        }
        if (!ready || !weaponPin)
        {
            Require(partial.WeaponAttacks is null && partial.HandIntents is null && partial.WieldOffers is null);
        }
        else
        {
            Require(partial.WeaponAttacks is not null && partial.HandIntents is not null && partial.WieldOffers is not null);
            ValidateWeapons(envelope);
        }

        Require(advancement.Status == DndAdvancementResponse.AdvancementStatus.Supported
            && advancement.CapabilityId == "character-advancement" && advancement.CapabilityVersion == 1
            && advancement.Reasons.Count == 0);
        Require(Unique(advancement.Entries.Select(entry => entry.EntryId))
            && Unique(advancement.Entries.Select(entry => entry.Order))
            && Unique(advancement.Gains.Select(gain => gain.GainId)));
        foreach (var gain in advancement.Gains)
        {
            Require(advancement.Entries.Any(entry => entry.EntryId == gain.EntryId));
            Require(Enum.IsDefined(gain.State) && Enum.IsDefined(gain.Activity)
                && Enum.IsDefined(gain.Method) && Enum.IsDefined(gain.Role));
            var accepted = gain.State == FighterAdvancementFacts.HitPointGainState.Accepted;
            Require(accepted == gain.ConstitutionModifierAtGain.HasValue && accepted == gain.AcceptedBase.HasValue);
            if (!ready || gain.Activity == DndAdvancementResponse.GainActivity.Dormant)
            {
                Require(gain.CurrentConstitutionModifier is null && gain.CurrentAdjustment is null
                    && gain.CurrentContribution is null);
            }
            if (!accepted)
            {
                Require(gain.CurrentAdjustment is null && gain.CurrentContribution is null);
            }
            Require(gain.CurrentAdjustment.HasValue == gain.CurrentContribution.HasValue);
        }
        if (ready)
        {
            ValidatePartial(partial, advancement);
        }
        ValidateChoices(envelope);
        ValidateNumeric(envelope, ready);
        ValidateHistorical(envelope);
    }

    internal static void ValidateSources(DndF05BuildResponse envelope, BuildRules rules, ICharacterComposition composition,
        BuildView view)
    {
        Require(envelope.Build.Content.PackId == rules.Content.PackId
            && envelope.Build.Content.PackVersion == rules.Content.PackVersion
            && envelope.Build.Content.CharacterElementId == rules.Content.CharacterElementId);
        var weaponPin = rules.Content.PackVersion is "1.2.0" or "1.3.0";
        Require(envelope.PartialResults.IncludeWeaponFields == weaponPin);
        var sensePin = rules.Content.PackId == "srd-5.2.1-f05" && rules.Content.PackVersion == "1.3.0";
        Require(envelope.PartialResults.IncludeFeatSenseFields == sensePin);
        var senseFacts = BuildRules.Facts(composition);
        var expectedSenses = DndPartialProjection.ProjectFeatSenses(rules, senseFacts, view);
        if (sensePin && envelope.PartialResults.CalculationStatus == ProcessingStatus.Ready)
        {
            Require(SameProjection(envelope.PartialResults.FeatSenses, expectedSenses));
        }
        if (expectedSenses.Count > 0)
        {
            Require(!envelope.Build.SheetReady && envelope.Build.Sheet is null
                && envelope.Build.ReadinessIssues.Any(issue => issue.Code == "sense.sheet-projection-unavailable"));
        }
        if (weaponPin && envelope.PartialResults.CalculationStatus == ProcessingStatus.Ready)
        {
            // Recompute from the same authorized snapshot and view, not a second read.
            // Compare the entire deterministic projection, including ownership, pinned
            // use/hand identities, retained intent and all contribution provenance.
            var expectedWeapons = DndWeaponProjection.Project(rules, composition, view);
            Require(SameProjection(envelope.PartialResults.WieldOffers, expectedWeapons.Offers)
                && SameProjection(envelope.PartialResults.HandIntents, expectedWeapons.Intents)
                && SameProjection(envelope.PartialResults.WeaponAttacks, expectedWeapons.Attacks));
        }
        var facts = BuildRules.Facts(composition).Advancement!;
        if (rules.Content.PackVersion == "1.0.0")
        {
            Require(envelope.NumericDecisions.Count == 0
                && envelope.HistoricalClassChoices.Count == facts.ClassChoices.Count);
            for (var index = 0; index < facts.ClassChoices.Count; index++)
            {
                var saved = facts.ClassChoices[index];
                var projected = envelope.HistoricalClassChoices[index];
                Require(projected.SelectionId == FighterChoiceIdentity.Selection(
                    Guid.Parse(saved.EntryId), saved.GrantPath, saved.DecisionId)
                    && projected.Answers.Select(answer => answer.AnswerId).SequenceEqual(saved.Answers, StringComparer.Ordinal)
                    && projected.Answers.All(answer => rules.Element(answer.AnswerId).Name == answer.AnswerName));
            }
            return;
        }

        var expected = new HashSet<(string SelectionId, string FeatId, string ChildId)>();
        foreach (var intent in facts.AbilityIncreases!)
        {
            var selection = FighterChoiceIdentity.Selection(Guid.Parse(intent.EntryId), intent.GrantPath, intent.DecisionId);
            expected.Add((selection, intent.FeatElementId, intent.ChildDecisionId));
        }
        foreach (var parent in facts.ClassChoices)
        {
            var selection = FighterChoiceIdentity.Selection(Guid.Parse(parent.EntryId), parent.GrantPath, parent.DecisionId);
            if (!view.Selections.Any(item => item.Id == selection))
            {
                continue;
            }
            foreach (var feat in parent.Answers)
            {
                if (rules.Element(feat).Property<FeatDefinitionProperty>()?.AbilityIncrease is { } declaration)
                {
                    expected.Add((selection, feat, declaration.Id));
                }
            }
        }
        Require(expected.SetEquals(envelope.NumericDecisions.Select(item => (item.SelectionId, item.FeatId, item.ChildDecisionId))));
        foreach (var item in envelope.NumericDecisions)
        {
            var declaration = rules.Element(item.FeatId).Property<FeatDefinitionProperty>()?.AbilityIncrease;
            Require(declaration is not null && declaration.Id == item.ChildDecisionId && declaration.Maximum == item.Maximum);
            Require(declaration!.AbilityIds.SequenceEqual(item.AllowedAbilities.Select(ability => ability.AbilityId), StringComparer.Ordinal)
                && declaration.Options.Select(option => (option.Count, option.Amount))
                    .SequenceEqual(item.Options.Select(option => (option.Count, option.Amount)))
                && item.AllowedAbilities.All(ability => rules.Element(ability.AbilityId).Name == ability.Label));
            var saved = facts.AbilityIncreases.SingleOrDefault(intent =>
                FighterChoiceIdentity.Selection(Guid.Parse(intent.EntryId), intent.GrantPath, intent.DecisionId) == item.SelectionId
                && intent.FeatElementId == item.FeatId && intent.ChildDecisionId == item.ChildDecisionId);
            var parent = facts.ClassChoices.SingleOrDefault(choice =>
                FighterChoiceIdentity.Selection(Guid.Parse(choice.EntryId), choice.GrantPath, choice.DecisionId) == item.SelectionId);
            var relationship = parent is null ? ParentRelationshipState.Absent
                : parent.Answers.Contains(item.FeatId, StringComparer.Ordinal) ? ParentRelationshipState.Selected
                : ParentRelationshipState.Replaced;
            Require(item.ParentRelationship == relationship);
            Require((saved is null) == (item.Intent is null));
            if (saved is not null)
            {
                Require(saved.Increases.Select(increase => (increase.AbilityElementId, increase.Amount))
                    .SequenceEqual(item.Intent!.Increases.Select(increase => (increase.AbilityId, increase.Amount))));
            }
            ValidateNumericSourceState(item, parent, saved, rules, view,
                envelope.PartialResults.CalculationStatus == ProcessingStatus.Ready);
        }
    }

    // Reconstruct the matrix from saved parent/child facts and the same Ruleset
    // view, not from response annotations or the possibly forged response state.
    // Per-occurrence contributions already reflect independent qualification,
    // ordered caps and cycle exclusions in that view.
    private static void ValidateNumericSourceState(DndNumericDecisionResponse item,
        FighterAdvancementFacts.ClassChoice? parent, FighterAdvancementFacts.AbilityIncreaseDecision? saved,
        BuildRules rules, BuildView view, bool ready)
    {
        var selected = parent?.Answers.Contains(item.FeatId, StringComparer.Ordinal) == true;
        var selection = view.Selections.SingleOrDefault(value => value.Id == item.SelectionId);
        var candidate = selection?.CandidateResults.SingleOrDefault(value => value.Element.Id == item.FeatId);
        var active = selection?.AnswerStatuses.SingleOrDefault(answer => answer.AnswerId == item.FeatId)?.State
            == AnswerState.Active;
        var implemented = rules.IsChoiceImplemented(item.SelectionId, item.FeatId);
        Require(item.ImplementationSupport.State == (implemented ? SupportState.Supported : SupportState.Unsupported));
        if (selected && selection is not null && ready)
        {
            Require(item.ParentEligibility is not null);
            var expectedEligibility = candidate?.Eligibility.State switch
            {
                EligibilityState.Eligible => QualificationState.Eligible,
                EligibilityState.Unresolved => QualificationState.Unresolved,
                _ => QualificationState.Unmet
            };
            Require(item.ParentEligibility!.State == expectedEligibility);
            if (candidate is not null)
            {
                var reasons = candidate.Eligibility.Reasons.Select(reason => new CharacterReasonResponse(
                    reason.Code, reason.Message, new(reason.Subject.Kind, reason.Subject.Id, reason.Subject.OriginId),
                    reason.Dependencies.Select(dependency =>
                        new CharacterReasonSubjectResponse(dependency.Kind, dependency.Id, dependency.OriginId)).ToArray())).ToArray();
                Require(SameProjection(item.ParentEligibility.Reasons, reasons));
            }
            else
            {
                Require(item.ParentEligibility.Reasons.Count == 1
                    && item.ParentEligibility.Reasons[0].Code == "answer.not-offered");
            }
        }
        else
        {
            Require(item.ParentEligibility is null);
        }

        var inactive = !selected || selection is null;
        var invalid = !inactive && (selection!.ExcessCount > 0 || candidate is null
            || ready && candidate.Eligibility.State == EligibilityState.Unmet);
        var pairs = saved?.Increases.Select(increase =>
            view.FeatAbilityContributions.SingleOrDefault(contribution =>
                contribution.SourceOccurrenceId == item.AnswerOccurrenceId
                && contribution.AbilityElementId == increase.AbilityElementId)).ToArray();
        var calculated = pairs is not null && pairs.All(pair => pair is { Applied: not null, Suppressed: not null });
        DecisionState state;
        AvailabilityState availability;
        string? reason;
        if (inactive)
        {
            state = DecisionState.Inactive;
            availability = AvailabilityState.Unavailable;
            reason = "decision.dormant";
        }
        else if (invalid)
        {
            state = DecisionState.Invalid;
            availability = AvailabilityState.Unavailable;
            reason = "decision.parent-invalid";
        }
        else if (!ready)
        {
            state = DecisionState.Unresolved;
            availability = AvailabilityState.Unresolved;
            reason = "decision.dependencies-unresolved";
        }
        else if (!implemented)
        {
            state = DecisionState.Unresolved;
            availability = AvailabilityState.Unavailable;
            reason = "feat.dependencies-unavailable";
        }
        else if (candidate?.Eligibility.State != EligibilityState.Eligible || !active)
        {
            state = DecisionState.Unresolved;
            availability = AvailabilityState.Unresolved;
            reason = "decision.dependencies-unresolved";
        }
        else if (saved is null)
        {
            state = DecisionState.Missing;
            availability = AvailabilityState.Available;
            reason = "decision.missing";
        }
        else if (!calculated)
        {
            state = DecisionState.Unresolved;
            availability = AvailabilityState.Unresolved;
            reason = "calculation.unresolved";
        }
        else
        {
            state = DecisionState.Valid;
            availability = AvailabilityState.Available;
            reason = null;
        }
        Require(item.State == state && item.Availability.State == availability);
        Require(reason is null ? item.Reasons.Count == 0
            : item.Reasons.Count == 1 && item.Reasons[0].Code == reason);
        Require(availability == AvailabilityState.Available ? item.Availability.Reasons.Count == 0
            : SameProjection(item.Availability.Reasons, item.Reasons));

        var publish = ready && active && implemented && candidate?.Eligibility.State == EligibilityState.Eligible
            && state is DecisionState.Valid or DecisionState.Unresolved && !inactive && !invalid;
        if (saved is not null)
        {
            for (var index = 0; index < saved.Increases.Count; index++)
            {
                var expected = publish ? pairs![index] : null;
                var actual = item.Intent!.Increases[index];
                Require(actual.Applied == expected?.Applied && actual.Suppressed == expected?.Suppressed);
            }
        }
    }

    private static bool SameProjection<T>(IReadOnlyList<T>? actual, IReadOnlyList<T> expected)
    {
        return actual is not null && JsonSerializer.Serialize(actual) == JsonSerializer.Serialize(expected);
    }

    private static void ValidateWeapons(DndF05BuildResponse envelope)
    {
        var build = envelope.Build;
        var partial = envelope.PartialResults;
        var offers = partial.WieldOffers!;
        var intents = partial.HandIntents!;
        var attacks = partial.WeaponAttacks!;
        Require(Unique(offers.Select(offer => offer.OwnedItemId))
            && Unique(intents.Select(intent => intent.OwnedItemId))
            && Unique(attacks.Select(attack => (attack.OwnedItemId, attack.UseId))));
        foreach (var offer in offers)
        {
            Require(!string.IsNullOrWhiteSpace(offer.OwnedItemId) && !string.IsNullOrWhiteSpace(offer.ElementId)
                && Enum.IsDefined(offer.State)
                && build.OwnedItems.Any(item => item.Id == offer.OwnedItemId && item.Quantity > 0 && item.CanWield));
            if (offer.State == DndWieldOfferState.Unresolved)
            {
                Require(offer.Reasons.Count > 0 && offer.Choices is null && offer.AutomaticHandIds is null);
                continue;
            }
            Require(offer.Choices is not null);
            if (offer.State == DndWieldOfferState.Unavailable)
            {
                Require(offer.Reasons.Count > 0 && offer.Choices.Count == 0 && offer.AutomaticHandIds is null);
                continue;
            }
            Require(offer.Reasons.Count == 0 && offer.Choices.Count > 0);
            var sets = new HashSet<string>(StringComparer.Ordinal);
            foreach (var choice in offer.Choices)
            {
                Require(choice.HandIds.Count > 0 && choice.HandIds.All(id => !string.IsNullOrWhiteSpace(id))
                    && Unique(choice.HandIds) && choice.Hands.Count == choice.HandIds.Count
                    && choice.Hands.Select(hand => hand.Id).SequenceEqual(choice.HandIds, StringComparer.Ordinal)
                    && choice.Hands.All(hand => !string.IsNullOrWhiteSpace(hand.Id) && !string.IsNullOrWhiteSpace(hand.Label))
                    && choice.Uses.Count > 0 && Unique(choice.Uses.Select(use => use.Id))
                    && choice.Uses.All(use => !string.IsNullOrWhiteSpace(use.Id) && !string.IsNullOrWhiteSpace(use.Label)
                        && Enum.IsDefined(use.Mode)));
                Require(sets.Add(string.Join("\0", choice.HandIds.Order(StringComparer.Ordinal))));
            }
            Require(offer.Choices.Count == 1
                ? offer.AutomaticHandIds is not null
                    && offer.AutomaticHandIds.Count == offer.Choices[0].HandIds.Count
                    && offer.AutomaticHandIds.ToHashSet(StringComparer.Ordinal).SetEquals(offer.Choices[0].HandIds)
                : offer.AutomaticHandIds is null);
        }
        foreach (var intent in intents)
        {
            Require(!string.IsNullOrWhiteSpace(intent.OwnedItemId) && intent.HandIds.Count > 0
                && intent.HandIds.All(id => !string.IsNullOrWhiteSpace(id)) && Unique(intent.HandIds)
                && Enum.IsDefined(intent.State)
                && (intent.State == DndHandState.Active) == (intent.Reasons.Count == 0));
            if (intent.State == DndHandState.Active)
            {
                Require(build.WeaponId == intent.OwnedItemId && offers.Any(offer =>
                    offer.OwnedItemId == intent.OwnedItemId && offer.State == DndWieldOfferState.Available
                    && offer.Choices!.Any(choice => choice.HandIds.Count == intent.HandIds.Count
                        && choice.HandIds.ToHashSet(StringComparer.Ordinal).SetEquals(intent.HandIds))));
            }
        }
        foreach (var attack in attacks)
        {
            Require(!string.IsNullOrWhiteSpace(attack.OwnedItemId) && !string.IsNullOrWhiteSpace(attack.ElementId)
                && !string.IsNullOrWhiteSpace(attack.UseId) && !string.IsNullOrWhiteSpace(attack.Name)
                && Enum.IsDefined(attack.Mode) && Enum.IsDefined(attack.Delivery)
                && build.WeaponId == attack.OwnedItemId);
            Require(attack.Contributions.All(value => Enum.IsDefined(value.Kind) && !string.IsNullOrWhiteSpace(value.Source)));
            var mastery = attack.Mastery;
            Require(Enum.IsDefined(mastery.State) && (mastery.Effect is null || Enum.IsDefined(mastery.Effect.Value))
                && Unique(mastery.Sources.Select(source => source.AnswerOccurrenceId)));
            Require(mastery.State switch
            {
                DndWeaponMasteryState.Absent => mastery.Effect is null && mastery.Sources.Count == 0 && mastery.Issues.Count == 0,
                DndWeaponMasteryState.Resolved => mastery.Effect is not null && mastery.Sources.Count == 1 && mastery.Issues.Count == 0,
                _ => mastery.Effect is null && mastery.Issues.Count > 0
            });
            foreach (var source in mastery.Sources)
            {
                Require(FighterChoiceIdentity.TryReadSelection(source.SelectionId, out var origin) && origin is not null
                    && source.AnswerOccurrenceId == FighterChoiceIdentity.Answer(origin.EntryId, origin.GrantPath,
                        origin.DecisionId, source.AnswerId)
                    && envelope.ChoiceAnnotations.RetainedAnswers.Count(answer =>
                        answer.DecisionId == source.SelectionId && answer.AnswerId == source.AnswerId
                        && answer.AnswerOccurrenceId == source.AnswerOccurrenceId) == 1);
                if (mastery.State == DndWeaponMasteryState.Resolved)
                {
                    Require(build.RetainedAnswers.Count(answer => answer.DecisionId == source.SelectionId
                        && answer.AnswerId == source.AnswerId && answer.State == "active") == 1);
                }
            }
            if (attack.State == ResultState.Resolved)
            {
                Require(intents.Any(intent => intent.OwnedItemId == attack.OwnedItemId && intent.State == DndHandState.Active)
                    && attack.Contributions.Count(value => value.Kind == DndAttackContributionKind.ItemUse
                        && value.Source == $"{attack.OwnedItemId}/{attack.UseId}" && value.Value is null) == 1
                    && attack.Contributions.Count(value => value.Kind == DndAttackContributionKind.Ability && value.Value is not null) == 1
                    && attack.Contributions.Count(value => value.Kind == DndAttackContributionKind.Proficiency && value.Value is not null) == 1
                    && attack.Contributions.All(value => value.Kind == DndAttackContributionKind.ItemUse
                        ? value.Value is null : value.Value is not null)
                    && attack.Contributions.Where(value => value.Value is not null).Sum(value => (long)value.Value!.Value) == attack.ToHit);
            }
        }
    }

    private static readonly ConcurrentDictionary<Type, (PropertyInfo Property, NullabilityInfo Nullability)[]> _graphProperties = new();

    // Validate the actual non-null contract before any member dereference. Nullability
    // metadata distinguishes required nullable values from malformed required references.
    private static void ValidateRequiredGraph(object? value, NullabilityInfo? nullability = null)
    {
        if (value is null)
        {
            Require(nullability?.ReadState != NullabilityState.NotNull);
            return;
        }
        var type = value.GetType();
        if (type.IsValueType || value is string)
        {
            return;
        }
        if (value is IEnumerable sequence)
        {
            var element = nullability?.ElementType ?? nullability?.GenericTypeArguments.FirstOrDefault();
            foreach (var item in sequence)
            {
                ValidateRequiredGraph(item, element);
            }
            return;
        }
        foreach (var (property, info) in _graphProperties.GetOrAdd(type, static current =>
        {
            var context = new NullabilityInfoContext();
            return current.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(property => property.GetIndexParameters().Length == 0
                    && property.GetCustomAttribute<JsonIgnoreAttribute>()?.Condition != JsonIgnoreCondition.Always)
                .Select(property => (property, context.Create(property))).ToArray();
        }))
        {
            ValidateRequiredGraph(property.GetValue(value), info);
        }
    }

    private static void ValidatePartial(DndPartialResults partial, DndAdvancementResponse advancement)
    {
        var statistics = partial.Statistics!;
        var entries = partial.Entries!;
        Require(Unique(statistics.Select(statistic => statistic.Id)) && Unique(entries.Select(entry => entry.Id)));
        foreach (var statistic in statistics)
        {
            Require(Enum.IsDefined(statistic.State)
                && (statistic.SemanticRole is null || Enum.IsDefined(statistic.SemanticRole.Value)));
            Require(statistic.State == ResultState.Resolved
                ? statistic.Value is not null && statistic.Issues.Count == 0
                : statistic.Value is null && statistic.Issues.Count > 0);
        }
        foreach (var entry in entries)
        {
            Require(Enum.IsDefined(entry.State));
            Require(entry.State == ResultState.Resolved
                ? entry.Issues.Count == 0
                : entry.Description is null && entry.Usage is null && entry.Issues.Count > 0);
        }
        if (advancement.CharacterLevel is { } level)
        {
            var levels = statistics.Where(statistic => statistic.SemanticRole == SemanticRole.CharacterLevel).ToArray();
            Require(levels.Length == 1 && levels[0].State == ResultState.Resolved && levels[0].Value == level);
            Require(statistics.Count(statistic => statistic.SemanticRole == SemanticRole.MaximumHitPoints) == 1);
        }
        foreach (var attack in partial.WeaponAttacks ?? [])
        {
            Require(Enum.IsDefined(attack.State));
            Require(attack.State == ResultState.Resolved
                ? attack.ToHit is not null && attack.Damage is not null && attack.Issues.Count == 0
                : attack.ToHit is null && attack.Damage is null && attack.Issues.Count > 0);
        }
    }

    private static void ValidateChoices(DndF05BuildResponse envelope)
    {
        var build = envelope.Build;
        var annotations = envelope.ChoiceAnnotations;
        Require(Unique(build.Selections.Select(selection => selection.Id))
            && Unique(annotations.Selections.Select(selection => selection.SelectionId))
            && Unique(build.RetainedAnswers.Select(answer => (answer.DecisionId, answer.AnswerId)))
            && Unique(annotations.RetainedAnswers.Select(answer => (answer.DecisionId, answer.AnswerId))));
        Require(build.Selections.Count == annotations.Selections.Count
            && build.RetainedAnswers.Count == annotations.RetainedAnswers.Count);
        foreach (var selection in build.Selections)
        {
            var annotation = annotations.Selections.SingleOrDefault(item => item.SelectionId == selection.Id);
            Require(annotation is not null);
            ValidateOrigin(selection.Id, annotation!.OriginKind, annotation.ClassOrigin);
            if (annotation.ClassOrigin is { } origin)
            {
                Require(envelope.Advancement.Entries.Count(entry => entry.EntryId == origin.EntryId) == 1);
            }
            Require(Unique(selection.Options.Select(option => option.Id))
                && Unique(annotation.OptionSupports.Select(option => option.OptionId))
                && selection.Options.Count == annotation.OptionSupports.Count);
            foreach (var option in selection.Options)
            {
                var support = annotation.OptionSupports.SingleOrDefault(item => item.OptionId == option.Id);
                Require(support is not null);
                ValidateSupport(support!.ImplementationSupport);
            }
            foreach (var answer in selection.RecordedAnswers)
            {
                Require(answer.DecisionId == selection.Id && build.RetainedAnswers.Any(item =>
                    item.DecisionId == answer.DecisionId && item.AnswerId == answer.AnswerId
                    && item.State == answer.State));
            }
        }
        foreach (var answer in build.RetainedAnswers)
        {
            var annotation = annotations.RetainedAnswers.SingleOrDefault(item =>
                item.DecisionId == answer.DecisionId && item.AnswerId == answer.AnswerId);
            Require(annotation is not null);
            ValidateOrigin(answer.DecisionId, annotation!.OriginKind, annotation.ClassOrigin);
            var liveSelection = build.Selections.SingleOrDefault(item => item.Id == answer.DecisionId);
            Require(liveSelection is null || liveSelection.RecordedAnswers.Any(item =>
                item.DecisionId == answer.DecisionId && item.AnswerId == answer.AnswerId && item.State == answer.State));
            if (annotation.ClassOrigin is { } origin)
            {
                Require(envelope.Advancement.Entries.Count(entry => entry.EntryId == origin.EntryId) == 1);
                Require(annotation.AnswerOccurrenceId == FighterChoiceIdentity.Answer(
                    origin.EntryId, origin.GrantPath, origin.DecisionId, answer.AnswerId));
                var selection = annotations.Selections.SingleOrDefault(item => item.SelectionId == answer.DecisionId);
                Require(selection is null || SameOrigin(selection.ClassOrigin, origin));
            }
            else
            {
                Require(annotation.AnswerOccurrenceId is null);
            }
        }
    }

    private static void ValidateNumeric(DndF05BuildResponse envelope, bool ready)
    {
        Require(Unique(envelope.NumericDecisions.Select(item =>
            (item.SelectionId, item.FeatId, item.ChildDecisionId))));
        foreach (var item in envelope.NumericDecisions)
        {
            Require(!string.IsNullOrWhiteSpace(item.FeatId) && !string.IsNullOrWhiteSpace(item.ChildDecisionId));
            ValidateOrigin(item.SelectionId, DndChoiceAnnotations.OriginKind.Class, item.ClassOrigin);
            Require(envelope.Advancement.Entries.Count(entry => entry.EntryId == item.ClassOrigin.EntryId) == 1
                && item.AnswerOccurrenceId == FighterChoiceIdentity.Answer(item.ClassOrigin.EntryId,
                    item.ClassOrigin.GrantPath, item.ClassOrigin.DecisionId, item.FeatId));
            Require(Enum.IsDefined(item.ParentRelationship) && Enum.IsDefined(item.State)
                && Enum.IsDefined(item.Availability.State));
            ValidateSupport(item.ImplementationSupport);
            if (item.ParentEligibility is { } eligibility)
            {
                Require(Enum.IsDefined(eligibility.State)
                    && (eligibility.State == QualificationState.Eligible) == (eligibility.Reasons.Count == 0));
                Require(ready && item.ParentRelationship == ParentRelationshipState.Selected);
            }
            Require((item.Availability.State == AvailabilityState.Available) == (item.Availability.Reasons.Count == 0));
            Require((item.State == DecisionState.Valid) == (item.Reasons.Count == 0));
            Require(item.AllowedAbilities.Count > 0 && item.Maximum > 0 && item.Options.Count > 0
                && Unique(item.AllowedAbilities.Select(ability => ability.AbilityId))
                && Unique(item.Options.Select(option => (option.Count, option.Amount)))
                && item.AllowedAbilities.All(ability => !string.IsNullOrWhiteSpace(ability.AbilityId)
                    && !string.IsNullOrWhiteSpace(ability.Label))
                && item.Options.All(option => option.Count > 0 && option.Amount > 0));
            var selection = envelope.ChoiceAnnotations.Selections.SingleOrDefault(value => value.SelectionId == item.SelectionId);
            var genericSelection = envelope.Build.Selections.SingleOrDefault(value => value.Id == item.SelectionId);
            if (selection is not null)
            {
                Require(SameOrigin(selection.ClassOrigin, item.ClassOrigin));
                var support = selection.OptionSupports.SingleOrDefault(option => option.OptionId == item.FeatId);
                if (support is not null)
                {
                    Require(support.ImplementationSupport.State == item.ImplementationSupport.State);
                }
            }
            if (genericSelection is not null)
            {
                var selected = genericSelection.RecordedAnswers.Any(answer => answer.AnswerId == item.FeatId);
                Require((item.ParentRelationship == ParentRelationshipState.Selected) == selected);
                Require(!ready || !selected || item.ParentEligibility is not null);
            }
            var answer = envelope.ChoiceAnnotations.RetainedAnswers.SingleOrDefault(value =>
                value.DecisionId == item.SelectionId && value.AnswerId == item.FeatId);
            if (answer is not null)
            {
                Require(SameOrigin(answer.ClassOrigin, item.ClassOrigin)
                    && answer.AnswerOccurrenceId == item.AnswerOccurrenceId);
            }
            if (item.Availability.State == AvailabilityState.Available)
            {
                Require(ready && selection is not null && item.ParentRelationship == ParentRelationshipState.Selected
                    && item.ParentEligibility?.State == QualificationState.Eligible
                    && item.ImplementationSupport.State == SupportState.Supported
                    && genericSelection!.RecordedAnswers.Any(answer => answer.AnswerId == item.FeatId && answer.State == "active"));
            }
            if (item.State == DecisionState.Missing)
            {
                Require(item.Intent is null && item.Availability.State == AvailabilityState.Available);
            }
            if (item.State is DecisionState.Valid or DecisionState.Inactive)
            {
                Require(item.Intent is not null);
            }
            if (item.State == DecisionState.Inactive)
            {
                Require(item.Availability.State == AvailabilityState.Unavailable
                    && (item.ParentRelationship != ParentRelationshipState.Selected || genericSelection is null));
            }
            if (item.State == DecisionState.Valid)
            {
                Require(item.Availability.State == AvailabilityState.Available);
            }
            if (item.Intent is not { } intent)
            {
                continue;
            }
            Require(intent.Increases.Count > 0 && Unique(intent.Increases.Select(increase => increase.AbilityId))
                && item.Options.Any(option => option.Count == intent.Increases.Count
                    && intent.Increases.All(increase => increase.Amount == option.Amount)));
            foreach (var increase in intent.Increases)
            {
                Require(increase.Source == item.AnswerOccurrenceId && increase.Amount > 0
                    && item.AllowedAbilities.Any(ability => ability.AbilityId == increase.AbilityId));
                Require(increase.Applied.HasValue == increase.Suppressed.HasValue);
                if (increase.Applied is { } applied && increase.Suppressed is { } suppressed)
                {
                    Require(applied >= 0 && suppressed >= 0 && (long)applied + suppressed == increase.Amount
                        && ready && item.ParentRelationship == ParentRelationshipState.Selected
                        && item.ParentEligibility?.State == QualificationState.Eligible
                        && item.ImplementationSupport.State == SupportState.Supported
                        && genericSelection?.RecordedAnswers.Any(answer => answer.AnswerId == item.FeatId && answer.State == "active") == true
                        && item.State is DecisionState.Valid or DecisionState.Unresolved);
                }
                else
                {
                    Require(item.State != DecisionState.Valid);
                }
            }
        }
    }

    private static void ValidateHistorical(DndF05BuildResponse envelope)
    {
        var choices = envelope.HistoricalClassChoices;
        if (envelope.Build.Content.PackVersion != "1.0.0")
        {
            Require(choices.Count == 0);
        }
        Require(Unique(choices.Select(choice => choice.SelectionId))
            && Unique(choices.SelectMany(choice => choice.Answers.Select(answer => answer.AnswerOccurrenceId))));
        foreach (var choice in choices)
        {
            ValidateOrigin(choice.SelectionId, DndChoiceAnnotations.OriginKind.Class, choice.ClassOrigin);
            Require(Enum.IsDefined(choice.State) && choice.Reasons.Count > 0 && choice.Answers.Count > 0
                && Unique(choice.Answers.Select(answer => answer.AnswerId))
                && envelope.Advancement.Entries.Count(entry => entry.EntryId == choice.ClassOrigin.EntryId) == 1
                && !envelope.Build.Selections.Any(selection => selection.Id == choice.SelectionId)
                && !envelope.Build.RetainedAnswers.Any(answer => answer.DecisionId == choice.SelectionId));
            foreach (var answer in choice.Answers)
            {
                Require(!string.IsNullOrWhiteSpace(answer.AnswerId) && !string.IsNullOrWhiteSpace(answer.AnswerName)
                    && answer.AnswerOccurrenceId == FighterChoiceIdentity.Answer(choice.ClassOrigin.EntryId,
                        choice.ClassOrigin.GrantPath, choice.ClassOrigin.DecisionId, answer.AnswerId)
                    && !envelope.ChoiceAnnotations.RetainedAnswers.Any(item =>
                        item.AnswerOccurrenceId == answer.AnswerOccurrenceId));
            }
        }
    }

    private static void ValidateOrigin(string selectionId, DndChoiceAnnotations.OriginKind kind, ClassOriginValue? origin)
    {
        Require(!string.IsNullOrWhiteSpace(selectionId) && Enum.IsDefined(kind));
        if (kind == DndChoiceAnnotations.OriginKind.Other)
        {
            Require(origin is null);
            return;
        }
        Require(origin is not null && origin.EntryId != Guid.Empty && origin.GrantPath.Count > 0
            && origin.GrantPath.All(path => !string.IsNullOrWhiteSpace(path))
            && !string.IsNullOrWhiteSpace(origin.DecisionId)
            && selectionId == FighterChoiceIdentity.Selection(origin.EntryId, origin.GrantPath, origin.DecisionId));
    }

    private static bool SameOrigin(ClassOriginValue? left, ClassOriginValue right)
    {
        return left is not null && left.EntryId == right.EntryId && left.DecisionId == right.DecisionId
                && left.GrantPath.SequenceEqual(right.GrantPath, StringComparer.Ordinal);
    }

    private static void ValidateSupport(ImplementationSupportValue support)
    {
        Require(Enum.IsDefined(support.State) && (support.State == SupportState.Supported) == (support.Reasons.Count == 0));
    }

    private static bool Unique<T>(IEnumerable<T> values)
    {
        return values.Distinct().Count() == values.Count();
    }

    private static void Require([DoesNotReturnIf(false)] bool condition)
    {
        if (!condition)
        {
            throw new CharacterCapabilityEditConflictException("character.calculation-unavailable");
        }
    }
}

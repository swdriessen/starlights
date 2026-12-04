using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Endpoints.Building;
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.DndNumericDecisionResponse;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

// All members come from the same authorized state and the same Ruleset view.
internal static class DndF05EnvelopeProjection
{
    internal static DndF05BuildResponse Project(CharacterEditState state, BuildRules rules,
        CharacterAdvancementCapabilityProvider provider, long? acceptedRevision = null)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Advancement.DND5E5.ProjectEnvelope");
        var (response, view) = DndCharacterBuildSnapshotProjector.ProjectSnapshot(state, rules);
        var saved = BuildRules.Facts(state.Character.Build!.Composition).Advancement;
        if (rules.Content.PackVersion == "1.0.0"
            && saved is not null && saved.Entries.Any(entry => entry.Active && entry.ClassLevel > 1))
        {
            // The frozen historical build's higher-level full sheet is not recalculated by
            // the successor engine. Keep generic old-pin behavior untouched, but do not
            // publish that baseline as a current F05 envelope sheet.
            response = response with
            {
                Sheet = null,
                SheetReady = false,
                ReadinessIssues = response.ReadinessIssues.Concat([
                    Reason("advancement.calculation-unavailable",
                        "The historical higher-level full sheet is not available.", "capability", "character-advancement")
                ]).ToArray()
            };
        }
        var advancement = DndAdvancementProjection.Project(state, rules, view, provider);
        var partial = DndPartialProjection.Project(state, rules, view, provider);
        if (rules.Content.PackVersion is "1.2.0" or "1.3.0" && state.Status == "ready"
            && DndCharacterBuildSnapshotProjector.CanRepresentRequiredSenses(
                rules, view, BuildRules.Facts(state.Character.Build!.Composition))
            && partial.WeaponAttacks is { Count: > 0 } attacks
            && attacks.All(attack => attack.State == DndPartialResults.ResultState.Resolved)
            // The generic presentation reason also covers unresolved sheet-entry
            // templates. Resolving the weapon alone must not mask those failures.
            && view.Entries.All(entry => entry.CalculationIssues.Count == 0)
            && view.Statistics.All(statistic => statistic.Value.HasValue)
            && !DndCharacterBuildSnapshotProjector.HasUnresolvedAdvancement(view,
                BuildRules.Facts(state.Character.Build!.Composition), rules)
            && response.ReadinessIssues.Count > 0
            && response.ReadinessIssues.All(issue => issue.Code == "calculation.unresolved"
                && issue.Subject.Id == "sheet-presentation"))
        {
            var facts = BuildRules.Facts(state.Character.Build!.Composition);
            var sheet = DndCharacterBuildSnapshotProjector.Sheet(view, facts);
            response = response with
            {
                SheetReady = true,
                ReadinessIssues = [],
                Sheet = sheet with
                {
                    Attacks = DndCharacterBuildSnapshotProjector.GenericAttacks(
                        rules, state.Character.Build!.Composition, view, facts)
                }
            };
        }
        var annotations = Annotate(response, rules);
        var numeric = Numeric(state, response, rules, view, annotations);
        var historical = DndHistoricalChoiceProjection.Project(state, rules, provider, response, annotations);
        var envelope = new DndF05BuildResponse(response with { AcceptedRevision = acceptedRevision }, advancement,
            partial, annotations, numeric, historical);
        using (CharactersInstrumentation.StartActivity("Character.Advancement.DND5E5.ValidateEnvelope"))
        {
            DndF05EnvelopeValidator.Validate(envelope);
            DndF05EnvelopeValidator.ValidateSources(envelope, rules, state.Character.Build!.Composition, view);
        }
        return envelope;
    }

    private static DndChoiceAnnotations Annotate(CharacterBuildResponse response, BuildRules rules)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Advancement.DND5E5.AnnotateChoices");
        if (response.Selections.Select(selection => selection.Id).Distinct(StringComparer.Ordinal).Count()
                != response.Selections.Count
            || response.RetainedAnswers.Select(answer => (answer.DecisionId, answer.AnswerId)).Distinct().Count()
                != response.RetainedAnswers.Count)
        {
            throw new CharacterCapabilityEditConflictException("character.saved-state-invalid");
        }

        var selections = response.Selections.Select(selection =>
        {
            var origin = Origin(selection.Id);
            return new DndChoiceAnnotations.Selection(selection.Id,
                origin is null ? DndChoiceAnnotations.OriginKind.Other : DndChoiceAnnotations.OriginKind.Class,
                origin, selection.Options.Select(option => new DndChoiceAnnotations.OptionSupport(
                    option.Id, Support(rules, selection.Id, option.Id))).ToArray());
        }).ToArray();
        var retained = response.RetainedAnswers.Select(answer =>
        {
            var origin = Origin(answer.DecisionId);
            return new DndChoiceAnnotations.RetainedAnswer(answer.DecisionId, answer.AnswerId,
                origin is null ? DndChoiceAnnotations.OriginKind.Other : DndChoiceAnnotations.OriginKind.Class,
                origin, origin is null ? null : FighterChoiceIdentity.Answer(origin.EntryId,
                    origin.GrantPath, origin.DecisionId, answer.AnswerId));
        }).ToArray();
        return new(Array.AsReadOnly(selections), Array.AsReadOnly(retained));
    }

    private static ImplementationSupportValue Support(BuildRules rules, string selectionId, string optionId)
    {
        if (rules.IsChoiceImplemented(selectionId, optionId))
        {
            return new(SupportState.Supported, []);
        }

        var spell = optionId == "srd521:origin-feat:magic-initiate";
        var twoWeapon = optionId == "srd521:fighting-style:two-weapon-fighting";
        return new(SupportState.Unsupported,
            [Reason(spell ? "feat.spell-access-unavailable" : twoWeapon ? "feat.light-weapon-damage-unavailable" : "feat.dependencies-unavailable",
                spell ? "Feat-origin spell access is not available."
                    : twoWeapon ? "The qualifying Light-weapon extra-damage calculation is not available."
                    : "This choice's required mechanics are not available.",
                "element", optionId)]);
    }

    private static ClassOriginValue? Origin(string selectionId)
    {
        return FighterChoiceIdentity.TryReadSelection(selectionId, out var origin) && origin is not null
                ? new(origin.EntryId, origin.GrantPath, origin.DecisionId) : null;
    }

    private sealed record NumericKey(string EntryId, string Path, string DecisionId, string FeatId, string ChildId);
    private sealed record NumericOccurrence(FighterAdvancementFacts.ClassChoice? Parent,
        FighterAdvancementFacts.AbilityIncreaseDecision? Intent, IReadOnlyList<string> Path,
        string EntryId, string DecisionId, string FeatId, string ChildId);

    private static IReadOnlyList<DndNumericDecisionResponse> Numeric(CharacterEditState state,
        CharacterBuildResponse build, BuildRules rules, BuildView view, DndChoiceAnnotations annotations)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Advancement.DND5E5.ProjectNumericDecisions");
        var facts = BuildRules.Facts(state.Character.Build!.Composition).Advancement!;
        if (rules.Content.PackVersion == "1.0.0")
        {
            return [];
        }

        var occurrences = new Dictionary<NumericKey, NumericOccurrence>();
        static NumericKey Key(string entry, IReadOnlyList<string> path, string decision, string feat, string child)
            // Length-prefix the path through the existing canonical opaque identity.
            => new(entry, FighterChoiceIdentity.Selection(Guid.Parse(entry), path, decision), decision, feat, child);
        foreach (var intent in facts.AbilityIncreases!)
        {
            var parent = facts.ClassChoices.SingleOrDefault(choice => choice.EntryId == intent.EntryId
                && choice.DecisionId == intent.DecisionId
                && choice.GrantPath.SequenceEqual(intent.GrantPath, StringComparer.Ordinal));
            occurrences.Add(Key(intent.EntryId, intent.GrantPath, intent.DecisionId, intent.FeatElementId, intent.ChildDecisionId),
                new(parent, intent, intent.GrantPath, intent.EntryId, intent.DecisionId, intent.FeatElementId, intent.ChildDecisionId));
        }

        foreach (var parent in facts.ClassChoices)
        {
            var selectionId = FighterChoiceIdentity.Selection(Guid.Parse(parent.EntryId), parent.GrantPath, parent.DecisionId);
            if (!build.Selections.Any(selection => selection.Id == selectionId))
            {
                continue;
            }

            foreach (var featId in parent.Answers)
            {
                var decision = rules.Element(featId).Property<FeatDefinitionProperty>()?.AbilityIncrease;
                if (decision is null)
                {
                    continue;
                }

                var key = Key(parent.EntryId, parent.GrantPath, parent.DecisionId, featId, decision.Id);
                occurrences.TryAdd(key, new(parent, null, parent.GrantPath, parent.EntryId,
                    parent.DecisionId, featId, decision.Id));
            }
        }

        var entryOrder = facts.Entries.ToDictionary(entry => entry.EntryId, entry => entry.Order, StringComparer.Ordinal);
        var result = occurrences.Values.OrderBy(item => entryOrder[item.EntryId])
            .ThenBy(item => int.Parse(item.Path.Last().Split(':').Last(), System.Globalization.CultureInfo.InvariantCulture))
            .ThenBy(item => string.Join("\0", item.Path), StringComparer.Ordinal)
            .ThenBy(item => item.DecisionId, StringComparer.Ordinal)
            .ThenBy(item => item.FeatId, StringComparer.Ordinal)
            .ThenBy(item => item.ChildId, StringComparer.Ordinal)
            .Select(item => NumericItem(item, state, build, rules, view, annotations)).ToArray();
        return Array.AsReadOnly(result);
    }

    private static DndNumericDecisionResponse NumericItem(NumericOccurrence item, CharacterEditState state,
        CharacterBuildResponse build, BuildRules rules, BuildView view, DndChoiceAnnotations annotations)
    {
        var entryId = Guid.Parse(item.EntryId);
        var selectionId = FighterChoiceIdentity.Selection(entryId, item.Path, item.DecisionId);
        var occurrence = FighterChoiceIdentity.Answer(entryId, item.Path, item.DecisionId, item.FeatId);
        var origin = new ClassOriginValue(entryId, item.Path, item.DecisionId);
        var selection = build.Selections.SingleOrDefault(candidate => candidate.Id == selectionId);
        var selected = item.Parent?.Answers.Contains(item.FeatId, StringComparer.Ordinal) == true;
        var relationship = selected ? ParentRelationshipState.Selected
            : item.Parent is null ? ParentRelationshipState.Absent : ParentRelationshipState.Replaced;
        var candidate = selection?.Options.SingleOrDefault(option => option.Id == item.FeatId);
        var support = candidate is null ? Support(rules, selectionId, item.FeatId)
            : annotations.Selections.Single(annotation => annotation.SelectionId == selectionId)
                .OptionSupports.Single(option => option.OptionId == item.FeatId).ImplementationSupport;
        var eligibility = selected && selection is not null && state.Status == "ready"
            ? candidate is null
                ? new ParentEligibilityValue(QualificationState.Unmet,
                    [Reason("answer.not-offered", "The retained feat is not currently offered.", "element", item.FeatId)])
                : new ParentEligibilityValue(candidate.Eligibility.State switch
                {
                    "eligible" => QualificationState.Eligible,
                    "unmet" => QualificationState.Unmet,
                    "unresolved" => QualificationState.Unresolved,
                    _ => throw new CharacterCapabilityEditConflictException("character.calculation-unavailable")
                }, candidate.Eligibility.Reasons)
            : null;
        var inactive = !selected || selection is null;
        var invalid = !inactive && (selection!.ExcessCount > 0 || candidate is null
            || eligibility?.State == QualificationState.Unmet);
        var parentActive = selection?.RecordedAnswers.SingleOrDefault(answer => answer.AnswerId == item.FeatId)?.State == "active";
        var pairs = item.Intent?.Increases.Select(increase =>
            view.FeatAbilityContributions.SingleOrDefault(contribution =>
                contribution.SourceOccurrenceId == occurrence && contribution.AbilityElementId == increase.AbilityElementId)).ToArray();
        var calculated = pairs is not null && pairs.All(pair => pair is { Applied: not null, Suppressed: not null });
        DecisionState decisionState;
        AvailabilityState availability;
        CharacterReasonResponse? reason;
        if (inactive)
        {
            decisionState = DecisionState.Inactive;
            availability = AvailabilityState.Unavailable;
            reason = Reason("decision.dormant", "The parent decision is inactive or its answer was replaced.", "selection", selectionId);
        }
        else if (invalid)
        {
            decisionState = DecisionState.Invalid;
            availability = AvailabilityState.Unavailable;
            reason = Reason("decision.parent-invalid", "The parent answer does not contribute.", "selection", selectionId);
        }
        else if (state.Status != "ready")
        {
            decisionState = DecisionState.Unresolved;
            availability = AvailabilityState.Unresolved;
            reason = Reason("decision.dependencies-unresolved", "The current calculation is not ready.", "selection", selectionId);
        }
        else if (support.State == SupportState.Unsupported)
        {
            decisionState = DecisionState.Unresolved;
            availability = AvailabilityState.Unavailable;
            reason = Reason("feat.dependencies-unavailable", "This class choice is not yet implemented.", "element", item.FeatId);
        }
        else if (support.State != SupportState.Supported || eligibility?.State != QualificationState.Eligible || !parentActive)
        {
            decisionState = DecisionState.Unresolved;
            availability = AvailabilityState.Unresolved;
            reason = Reason("decision.dependencies-unresolved", "The parent contribution cannot be verified.", "selection", selectionId);
        }
        else if (item.Intent is null)
        {
            decisionState = DecisionState.Missing;
            availability = AvailabilityState.Available;
            reason = Reason("decision.missing", "The Ability increase is incomplete.", "selection", selectionId);
        }
        else if (!calculated)
        {
            decisionState = DecisionState.Unresolved;
            availability = AvailabilityState.Unresolved;
            reason = Reason("calculation.unresolved", "The current Ability increase cannot be calculated.", "selection", selectionId);
        }
        else
        {
            decisionState = DecisionState.Valid;
            availability = AvailabilityState.Available;
            reason = null;
        }
        var declaration = rules.Element(item.FeatId).Property<FeatDefinitionProperty>()?.AbilityIncrease;
        if (declaration is null || declaration.Id != item.ChildId || inactive && item.Intent is null
            || selected && selection is not null && !annotations.Selections.Any(annotation =>
                annotation.SelectionId == selectionId && annotation.ClassOrigin is { } annotated
                && annotated.EntryId == origin.EntryId && annotated.DecisionId == origin.DecisionId
                && annotated.GrantPath.SequenceEqual(origin.GrantPath, StringComparer.Ordinal)))
        {
            throw new CharacterCapabilityEditConflictException("character.saved-state-invalid");
        }

        var canPublishPairs = state.Status == "ready" && parentActive
            && support.State == SupportState.Supported && eligibility?.State == QualificationState.Eligible
            && decisionState is DecisionState.Valid or DecisionState.Unresolved
            && !inactive && !invalid;
        var intent = item.Intent is null ? null : new RetainedIntent(item.Intent.Increases.Select((increase, index) =>
        {
            var pair = canPublishPairs ? pairs![index] : null;
            return new Increase(increase.AbilityElementId, increase.Amount, pair?.Applied, pair?.Suppressed, occurrence);
        }).ToArray());
        var reasons = reason is null ? Array.Empty<CharacterReasonResponse>() : [reason];
        var availabilityReasons = availability == AvailabilityState.Available ? [] : reasons;
        return new(selectionId, origin, item.FeatId, occurrence, item.ChildId, relationship, eligibility,
            support, new(availability, availabilityReasons),
            declaration.AbilityIds.Select(id => new AllowedAbility(id, rules.Element(id).Name)).ToArray(),
            declaration.Options.Select(option => new Option(option.Count, option.Amount)).ToArray(),
            declaration.Maximum, decisionState, reasons, intent);
    }

    private static CharacterReasonResponse Reason(string code, string message, string kind, string id)
    {
        return new(code, message, new(kind, id, null), []);
    }
}

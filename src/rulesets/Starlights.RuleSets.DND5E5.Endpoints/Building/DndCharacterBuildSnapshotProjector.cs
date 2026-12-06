using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;

namespace Starlights.RuleSets.DND5E5.Endpoints.Building;

internal sealed class DndCharacterBuildSnapshotProjector : ICharacterBuildSnapshotProjector
{
    public CharacterBuildResponse Project(CharacterEditState state, ICharacterBuildRules rules)
    {
        return ProjectSnapshot(state, DndRules(rules)).Response;
    }

    public CharacterBuildSummary Summarize(ICharacterBuildRules rules, ICharacterComposition composition)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Build.DND5E5.Summarize");
        var view = DndRules(rules).View(composition);
        return new(Array.AsReadOnly(view.Stages.Select(stage => stage.Id).ToArray()), view.BuildComplete);
    }

    public bool RequiresAbilityReplacementConfirmation(ICharacterBuildRules rules, ICharacterComposition composition,
        string method, bool reroll)
    {
        _ = DndRules(rules);
        var facts = BuildRules.Facts(composition);
        return reroll || method != facts.AbilityGeneration.Method && facts.Inputs.Count > 0;
    }

    private static BuildRules DndRules(ICharacterBuildRules rules)
    {
        return rules as BuildRules
                ?? throw new UnsupportedCharacterBuildException("The selected build policy is not supported by this projection.");
    }

    internal static (CharacterBuildResponse Response, BuildView View) ProjectSnapshot(
        CharacterEditState state, BuildRules rules)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Build.DND5E5.ProjectSnapshot");
        activity?.SetTag("character.revision", state.Revision);
        var build = state.Character.Build!;
        var view = rules.View(build.Composition);
        var facts = BuildRules.Facts(build.Composition);
        var ready = state.Status == "ready";
        var unresolvedAdvancement = HasUnresolvedAdvancement(view, facts, rules);
        var senseSheetAvailable = CanRepresentRequiredSenses(rules, view, facts);
        var typedSheet = ready && senseSheetAvailable ? TypedFighterSheet(rules, build.Composition, view, facts) : null;
        var sheetReady = ready && senseSheetAvailable && (view.SheetReady && !unresolvedAdvancement || typedSheet is not null);
        var stageByDecision = view.Stages.SelectMany(stage => stage.Sections
            .SelectMany(section => section.DecisionIds.Select(decisionId => (decisionId, stage.Id))))
            .GroupBy(item => item.decisionId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Id, StringComparer.Ordinal);
        var selections = view.Selections.Select(selection => new CharacterSelectionResponse(
            selection.Id, selection.Name, selection.Count, selection.Answers,
            selection.CandidateResults.Select(candidate => new CharacterOptionResponse(candidate.Element.Id,
                candidate.Element.Name, candidate.Element.Description)
            {
                SourceId = candidate.Element.SourceId ?? string.Empty,
                Eligibility = new(candidate.Eligibility.State.ToString().ToLowerInvariant(),
                    candidate.Eligibility.Reasons.Select(Reason).ToArray()),
                Decisions = candidate.Element.Rules.Where(rule => rule.Kind == "selection").Select(rule =>
                    new CharacterDecisionSummaryResponse(rule.Id, rule.Id.Replace('-', ' '), rule.Count)).ToArray(),
                Mechanics = candidate.Element.Rules.Where(rule => rule.Kind != "selection").Select(rule =>
                    new CharacterMechanicSummaryResponse(rule.Id, rule.Kind, $"Validated {rule.Kind} declaration.")).ToArray()
            }).ToArray())
        {
            OriginId = selection.OriginId ?? string.Empty,
            StageId = stageByDecision.GetValueOrDefault(selection.Id, "review"),
            Required = selection.Count > 0,
            RecordedCount = selection.RecordedCount,
            RemainingCount = selection.RemainingCount,
            ExcessCount = selection.ExcessCount,
            RecordedAnswers = selection.AnswerStatuses.Select(Recorded).ToArray()
        }).ToArray();
        var claims = view.Selections.Where(selection => selection.IsPackage).Select(selection => new CharacterEquipmentClaimResponse(
            selection.Id, selection.Name, facts.Receipts.Any(receipt => receipt.SelectionId == selection.Id)))
            .Concat(facts.Receipts.Where(receipt => !view.Selections.Any(selection => selection.Id == receipt.SelectionId))
                .Select(receipt => new CharacterEquipmentClaimResponse(receipt.SelectionId, rules.Element(receipt.OptionId).Name, true))).ToArray();
        var items = facts.Receipts.SelectMany(receipt => receipt.Items).Select(item =>
        {
            var element = rules.Element(item.ElementId);
            return new CharacterOwnedItemResponse(item.Id, element.Name, item.Quantity,
                element.Property<ArmorProperty>() is not null,
                element.Property<WeaponProperty>() is not null || element.Property<WeaponProfileProperty>() is not null);
        }).ToArray();
        var navigation = state.Character.Navigation ?? CharacterNavigation.Initial(view.Stages.FirstOrDefault()?.Id
            ?? throw new UnsupportedCharacterBuildException("The selected build has no navigation stage."));
        var navigationAvailable = view.Stages.Any(stage => stage.Id == navigation.LastStageId);
        var readinessIssues = view.ReadinessIssues.Select(Reason).ToList();
        if (!senseSheetAvailable)
        {
            readinessIssues.Add(new("sense.sheet-projection-unavailable",
                "The generic sheet cannot represent the required feat sense.",
                new("capability", "feat-senses", null), []));
        }
        if (HasUnimplementedSuccessorCalculation(view, facts, rules))
        {
            readinessIssues.Add(new("advancement.calculation-unavailable",
                "The current successor advancement calculation is not yet available.",
                new("capability", "character-advancement", null), []));
        }
        if (HasIncompleteFighterSuccessor(view, facts, rules))
        {
            readinessIssues.Add(new("advancement.selection-incomplete",
                "The current Fighter has incomplete or unverified required decisions.",
                new("capability", "character-advancement", null), []));
        }
        if (HasUnresolvedConstitution(view, facts))
        {
            readinessIssues.Add(new("constitution-unresolved", "Constitution is needed to calculate starting Hit Points.",
                new("statistic", "hit-points", null), [new("ability", "constitution", null)]));
        }
        if (typedSheet is not null)
        {
            readinessIssues.RemoveAll(issue => issue.Code == "advancement.calculation-unavailable"
                || issue.Code == "calculation.unresolved" && issue.Subject.Id == "sheet-presentation");
        }

        if (state.Status == "pending")
        {
            readinessIssues.Add(new("operation.pending", "The accepted Character operation is still being processed.",
                new("operation", state.OperationId?.ToString() ?? string.Empty, null), []));
        }
        else if (state.Status == "failed")
        {
            readinessIssues.Add(new("operation.failed", "The accepted Character operation failed and must be recalculated.",
                new("operation", state.OperationId?.ToString() ?? string.Empty, null), []));
        }

        var stages = view.Stages.Select(stage =>
        {
            var reasons = stage.Reasons.Select(Reason).ToArray();
            var stageState = stage.State;
            if (typedSheet is not null && stage.Id == "review" && stageState == "unavailable")
            {
                var remaining = reasons.Where(reason => !(reason.Code == "calculation.unresolved"
                    && reason.Subject.Kind == "occurrence" && reason.Subject.Id == "sheet-presentation")).ToArray();
                if (remaining.Length != reasons.Length)
                {
                    reasons = remaining;
                    if (reasons.Length == 0)
                    {
                        stageState = "complete";
                    }
                }
            }

            if (stage.Id == "review" && state.Status is "pending" or "failed")
            {
                var operationReason = readinessIssues.Single(issue => issue.Code == $"operation.{state.Status}");
                reasons = reasons.Append(operationReason).ToArray();
                stageState = "unavailable";
            }

            return new CharacterBuildStageResponse(stage.Id, stage.Label, stageState, reasons,
                stage.Sections.Select(section => new CharacterBuildSectionResponse(
                    section.Id, section.Kind, section.DecisionIds, section.AbilityIds, section.OfferIds)).ToArray());
        }).ToArray();
        var contentResponse = new CharacterBuildContentResponse(build.Content.PackId, build.Content.PackVersion,
            build.Content.CharacterElementId);
        var navigationResponse = new CharacterNavigationResponse(navigation.LastStageId,
            navigationAvailable ? "available" : "unavailable",
            new(navigation.Details.Concept, navigation.Details.Appearance, navigation.Details.Personality, navigation.Details.Backstory));
        var sheet = typedSheet;
        if (sheet is null && ready && senseSheetAvailable && (facts.Advancement is null || sheetReady))
        {
            sheet = Sheet(view, facts) with
            {
                Attacks = GenericAttacks(rules, build.Composition, view, facts)
            };
        }
        var optionGroups = view.CharacterOptionGroups.Select(group => new CharacterOptionGroupResponse(group.Id,
            group.Name, group.Offers.Select(offer => new CharacterOptionOfferResponse(offer.Id, offer.TargetElementId,
                offer.Name, offer.Description, offer.SourceId, offer.OfferDefault, offer.ElementDefault, offer.Override,
                offer.EffectiveEnabled, offer.DefaultSource, offer.OriginId,
                offer.Decisions.Select(decision => new CharacterDecisionSummaryResponse(decision.Id, decision.Name, decision.Count)).ToArray(),
                offer.Mechanics.Select(mechanic => new CharacterMechanicSummaryResponse(mechanic.Id, mechanic.Kind, mechanic.Summary)).ToArray())).ToArray())).ToArray();
        var currentAbilitiesAvailable = ready;
        var responseAbilities = view.Abilities.Select(ability => new CharacterAbilityResponse(ability.Id, ability.Name, ability.Input,
            currentAbilitiesAvailable ? ability.Score : null, currentAbilitiesAvailable ? ability.Modifier : null,
            currentAbilitiesAvailable ? ability.OrdinaryScore : null,
            ability.Maximum, ability.IsFallback, ability.Issue, ability.Sources)
        {
            Issues = ability.CalculationIssues.Select(Reason).ToArray()
        }).ToArray();
        var response = new CharacterBuildResponse(state.Character.Id, state.Character.Name, state.Revision, state.Status,
            state.OperationId, state.Failure, view.BuildComplete, sheetReady, selections, responseAbilities, claims, items,
            facts.ArmorId, facts.WeaponId, sheet,
            view.AbilityInputOptions,
            new(facts.AbilityGeneration.Method, facts.AbilityGeneration.Rolls.Select(roll => new CharacterAbilityRollResponse(roll.Dice, roll.Total)).ToArray(),
                view.PointsSpent, view.PointsSpent.HasValue ? 27 - view.PointsSpent.Value : null),
            null)
        {
            Content = contentResponse,
            Navigation = navigationResponse,
            Stages = stages,
            Sources = view.Sources.Select(source => new CharacterSourceResponse(source.Id, source.Name, source.Selected)).ToArray(),
            CharacterOptionGroups = optionGroups,
            RetainedAnswers = view.RetainedAnswers.Select(Recorded).ToArray(),
            CompletionIssues = view.CompletionIssues.Select(Reason).ToArray(),
            ReadinessIssues = readinessIssues.ToArray()
        };
        return (response, view);
    }

    internal static bool HasUnresolvedAdvancement(BuildView view, BuildFacts facts, BuildRules rules)
    {
        return HasUnimplementedSuccessorCalculation(view, facts, rules)
                || HasIncompleteFighterSuccessor(view, facts, rules)
                || HasUnresolvedConstitution(view, facts);
    }

    internal static bool CanRepresentRequiredSenses(BuildRules rules, BuildView view, BuildFacts facts)
    {
        return rules.FeatSenses(facts, view).Count == 0;
    }

    // The existing common attack shape can represent resolved typed attacks, but not
    // unresolved attacks or disadvantage. Use exactly the same projection for reads
    // and the calculation cache; never promote an incomplete or stale sheet.
    internal static CharacterSheetResponse? TypedFighterSheet(
        BuildRules rules, ICharacterComposition composition, BuildView view, BuildFacts facts)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Sheet.DND5E5.TypedFighter");
        if (rules.Content.PackId != "srd-5.2.1-f05" || rules.Content.PackVersion != "1.3.0"
            || rules.Content.CharacterElementId != "srd521:character:default"
            || facts.Advancement is not { } advancement
            || !advancement.Entries.Any(entry => entry.Active) || facts.WeaponId is null
            || !view.BuildComplete || view.CompletionIssues.Count != 0
            || view.Selections.SelectMany(selection => selection.AnswerStatuses)
                .Any(answer => answer.State != AnswerState.Active)
            || HasUnresolvedConstitution(view, facts)
            || view.ReadinessIssues.Count == 0
            || view.ReadinessIssues.Any(issue => issue.Code != "calculation.unresolved"
                || issue.Subject.Id != "sheet-presentation")
            || view.Statistics.Any(statistic => statistic.Value is null || statistic.CalculationIssues.Count != 0)
            || view.Entries.Any(entry => entry.CalculationIssues.Count != 0))
        {
            return null;
        }

        var attacks = DndWeaponProjection.Project(rules, composition, view).Attacks;
        if (attacks.Count == 0 || attacks.Any(attack => attack.State != DndPartialResults.ResultState.Resolved))
        {
            return null;
        }

        return Sheet(view, facts) with { Attacks = ProjectedAttacks(attacks) };
    }

    internal static IReadOnlyList<CharacterAttackResponse> GenericAttacks(
        BuildRules rules, ICharacterComposition composition, BuildView view, BuildFacts facts)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Sheet.DND5E5.Attacks");
        if (rules.Content.PackId != "srd-5.2.1-f05"
            || rules.Content.PackVersion is not ("1.2.0" or "1.3.0")
            || rules.Content.CharacterElementId != "srd521:character:default"
            || facts.Advancement is null)
        {
            return view.Attacks.Select(attack =>
                new CharacterAttackResponse(attack.Name, attack.ToHit, attack.Damage, attack.Mastery)).ToArray();
        }

        var attacks = DndWeaponProjection.Project(rules, composition, view).Attacks;
        if (attacks.Count == 0 || attacks.Any(attack => attack.State != DndPartialResults.ResultState.Resolved
                || attack.ToHit is null || attack.Damage is null))
        {
            return view.Attacks.Select(attack =>
                new CharacterAttackResponse(attack.Name, attack.ToHit, attack.Damage, null)).ToArray();
        }

        return ProjectedAttacks(attacks);
    }

    private static CharacterAttackResponse[] ProjectedAttacks(IReadOnlyList<DndWeaponAttack> attacks)
    {
        return attacks.Select(attack =>
            {
                var mastery = attack.Mastery.State == DndWeaponMasteryState.Resolved
                    ? attack.Mastery.Effect!.Value.ToString() : null;
                return new CharacterAttackResponse(attack.Name, attack.ToHit!.Value, attack.Damage!, mastery);
            }).ToArray();
    }

    private static bool HasIncompleteFighterSuccessor(BuildView view, BuildFacts facts, BuildRules rules)
    {
        return rules.Content.PackId == "srd-5.2.1-f05"
                && rules.Content.PackVersion == "1.3.0"
                && rules.Content.CharacterElementId == "srd521:character:default"
                && facts.Advancement is { } advancement
                && advancement.Entries.Any(entry => entry.Active)
                && (!view.BuildComplete || view.CompletionIssues.Count != 0
                    || view.Selections.SelectMany(selection => selection.AnswerStatuses)
                        .Any(answer => answer.State != AnswerState.Active));
    }

    private static bool HasUnimplementedSuccessorCalculation(BuildView view, BuildFacts facts, BuildRules rules)
    {
        return rules.Content.PackId == "srd-5.2.1-f05"
                && rules.Content.PackVersion is "1.2.0" or "1.3.0"
                && facts.Advancement is { } advancement
                && advancement.Entries.Any(entry => entry.Active && entry.ClassLevel > 1)
                // Until the generic sheet can faithfully represent typed wield/attack results,
                // only a complete, unarmed 1.3 snapshot can use its evaluated full sheet.
                && !(rules.Content.PackId == "srd-5.2.1-f05"
                    && rules.Content.PackVersion == "1.3.0"
                    && rules.Content.CharacterElementId == "srd521:character:default"
                    && facts.WeaponId is null
                    && view.BuildComplete && view.CompletionIssues.Count == 0
                    && view.ReadinessIssues.Count == 0
                    && view.Selections.SelectMany(selection => selection.AnswerStatuses)
                        .All(answer => answer.State == AnswerState.Active));
    }

    private static bool HasUnresolvedConstitution(BuildView view, BuildFacts facts)
    {
        var advancement = facts.Advancement;
        if (advancement is null || !advancement.Entries.Any(entry => entry.Active))
        {
            return false;
        }

        var constitution = view.Abilities.SingleOrDefault(ability => ability.Id == "constitution");
        return constitution is not { IsFallback: false, Issue: null, Modifier: not null, CalculationIssues.Count: 0 }
            || advancement.HitPointGains.Any(gain =>
                gain.State == FighterAdvancementFacts.HitPointGainState.Pending
                && advancement.Entries.Any(entry => entry.Active && entry.EntryId == gain.EntryId
                    && gain.ClassLevel <= entry.ClassLevel));
    }

    private static CharacterReasonResponse Reason(EligibilityReason reason)
    {
        return new(reason.Code, reason.Message, new(reason.Subject.Kind, reason.Subject.Id, reason.Subject.OriginId),
                reason.Dependencies.Select(dependency => new CharacterReasonSubjectResponse(
                    dependency.Kind, dependency.Id, dependency.OriginId)).ToArray());
    }

    private static CharacterRecordedAnswerResponse Recorded(RecordedAnswer answer)
    {
        return new(answer.DecisionId, answer.AnswerId, answer.State.ToString().ToLowerInvariant(),
                answer.Reasons.Select(Reason).ToArray());
    }

    internal static CharacterSheetResponse Sheet(BuildView view, BuildFacts facts)
    {
        return new(
        view.Statistics.Select(statistic => new CharacterStatisticResponse(statistic.Id, statistic.Name, statistic.Value, statistic.Sources)
        {
            Issues = statistic.CalculationIssues.Select(Reason).ToArray()
        }).ToArray(),
        view.Attacks.Select(attack => new CharacterAttackResponse(attack.Name, attack.ToHit, attack.Damage, attack.Mastery)).ToArray(),
        view.Entries.Select(entry => new CharacterSheetEntryResponse(entry.Name, entry.Description, entry.Usage, entry.Id)).ToArray(),
        facts.Receipts.Sum(receipt => receipt.Gold));
    }
}

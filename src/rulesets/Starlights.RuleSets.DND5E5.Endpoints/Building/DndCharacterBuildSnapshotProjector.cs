using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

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
        var sheetReady = ready && view.SheetReady;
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
                Decisions = candidate.Element.Rules.OfType<SelectionContentRule>().Select(rule =>
                    new CharacterDecisionSummaryResponse(rule.Id, rule.Id.Replace('-', ' '), rule.EffectiveCount)).ToArray(),
                Mechanics = candidate.Element.Rules.Where(rule => rule.Kind != "selection").Select(rule =>
                    new CharacterMechanicSummaryResponse(rule.Id, rule.Kind, $"Validated {rule.Kind} declaration.")).ToArray()
            }).ToArray())
        {
            OriginId = selection.OriginId ?? string.Empty,
            StageId = stageByDecision.GetValueOrDefault(selection.Id, "review"),
            Required = selection.Count is null or > 0,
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
                element.Property<WeaponProperty>() is not null);
        }).ToArray();
        var navigation = state.Character.Navigation ?? CharacterNavigation.Initial(view.Stages.FirstOrDefault()?.Id
            ?? throw new UnsupportedCharacterBuildException("The selected build has no navigation stage."));
        var navigationAvailable = view.Stages.Any(stage => stage.Id == navigation.LastStageId);
        var readinessIssues = view.ReadinessIssues.Select(Reason).ToList();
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
        CharacterSheetResponse? sheet = null;
        if (ready)
        {
            sheet = Sheet(view, facts) with { Attacks = GenericAttacks(view) };
        }
        var optionGroups = view.CharacterOptionGroups.Select(group => new CharacterOptionGroupResponse(group.Id,
            group.Name, group.Offers.Select(offer => new CharacterOptionOfferResponse(offer.Id, offer.TargetElementId,
                offer.Name, offer.Description, offer.SourceId, offer.OfferDefault, offer.ElementDefault, offer.Override,
                offer.EffectiveEnabled, offer.DefaultSource, offer.OriginId,
                offer.Decisions.Select(decision => new CharacterDecisionSummaryResponse(decision.Id, decision.Name, decision.Count)).ToArray(),
                offer.Mechanics.Select(mechanic => new CharacterMechanicSummaryResponse(mechanic.Id, mechanic.Kind, mechanic.Summary)).ToArray())).ToArray())).ToArray();
        var currentAbilitiesAvailable = ready;
        var responseAbilities = view.Abilities.Select(ability => new CharacterAbilityResponse(ability.Id, ability.Name, ability.Input, ability.BaseScore,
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

    internal static IReadOnlyList<CharacterAttackResponse> GenericAttacks(BuildView view)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Sheet.DND5E5.Attacks");
        return view.Attacks.Select(attack =>
            new CharacterAttackResponse(attack.Name, attack.ToHit, attack.Damage, attack.Mastery)).ToArray();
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

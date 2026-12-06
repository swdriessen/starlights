using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Building.Migration;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

public sealed partial class BuildRules
{
    internal EligibilityResult ValidateInitialMigrationRoot(PreparedFighterMigrationIntent prepared)
    {
        var intent = BuildEvaluationIntent.FromPrepared(prepared);
        var selectionId = FighterMigrationArtifacts.Root + "/class";
        var view = EvaluateInitialMigrationChoices(intent, null);
        var excludingRoot = intent.WithChoices(intent.Choices.Where(pair => pair.Key != selectionId)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));
        var preview = EvaluateInitialMigrationChoices(excludingRoot, null);
        var selection = preview.Selections.SingleOrDefault(item => item.Id == selectionId)
            ?? throw new InvalidSavedBuildCompositionException("The target root Selection is unavailable.");
        var fighter = _pack.Elements[FighterMigrationArtifacts.Fighter];
        // The exact frozen root has no prerequisite. Never bootstrap a different
        // root from a prospective class level, HP, or its own contributions.
        if (selection.RuleRequirement is not null || fighter.Requirement is not null
            || !ContentPack.Matches(selection.SelectionRule!, fighter))
        {
            throw new InvalidSavedBuildCompositionException("The target root requires an unsupported initial dependency.");
        }
        var qualification = QualifyInitialCandidate(fighter, selection, preview, excludingRoot,
            EligibilityResult.Eligible, null);
        if (qualification.State == EligibilityState.Eligible
            && !view.Occurrences.Any(occurrence => occurrence.Path == selectionId + "/" + fighter.Id
                && occurrence.Element.Id == fighter.Id))
        {
            throw new InvalidSavedBuildCompositionException("The qualified target Fighter root occurrence is absent.");
        }
        return qualification;
    }

    internal BuildView EvaluateInitialMigration(PreparedFighterMigrationIntent prepared, ValidatedFighterRootContext root)
    {
        if (!ReferenceEquals(root.Pack, _pack) || root.Entry != prepared.Entry)
        {
            throw new InvalidSavedBuildCompositionException("The calculation intent and target root proof disagree.");
        }
        var intent = BuildEvaluationIntent.FromPrepared(prepared);
        var choices = intent.Choices.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        foreach (var choice in prepared.ClassChoices)
        {
            choices.Add(FighterChoiceIdentity.Selection(Guid.Parse(choice.EntryId), choice.GrantPath, choice.DecisionId),
                choice.Answers);
        }
        var view = EvaluateInitialMigrationChoices(intent.WithChoices(choices), root);
        if (root.Active != view.Occurrences.Any(occurrence => occurrence.Path == root.Occurrence
                && occurrence.Element.Id == root.Entry.ClassElementId))
        {
            throw new InvalidSavedBuildCompositionException("The complete initial evaluation changed the target root.");
        }
        return view;
    }

    private BuildView EvaluateInitialMigrationChoices(BuildEvaluationIntent intent, ValidatedFighterRootContext? root)
    {
        BuildView Snapshot(IReadOnlyDictionary<string, IReadOnlyList<string>> choices)
        {
            var projected = intent.WithChoices(choices);
            return BuildSnapshotQualification.Evaluate(projected,
                disabled => EvaluateInitialMigrationCore(projected, root, disabled));
        }
        ChoiceQualificationEngine.Run Solve(IReadOnlyDictionary<string, IReadOnlyList<string>> initial,
            IReadOnlySet<ChoiceQualificationEngine.AnswerIdentity> excluded)
        {
            return ChoiceQualificationEngine.Solve(intent.Choices, initial, excluded, Snapshot,
                (selection, view, choices) => BuildRequirementEvaluation.Evaluate(selection.RuleRequirement, view,
                    intent.Inputs, new("selection", selection.Id, selection.OriginId)),
                (element, selection, view, choices, rule) =>
                    QualifyInitialCandidate(element, selection, view, intent.WithChoices(choices), rule, root),
                element => element.Property<FeatDefinitionProperty>() is null || HasImplementedFeat(element),
                id => _pack.Elements.GetValueOrDefault(id));
        }
        var resolved = ChoiceQualificationEngine.Resolve(intent.Choices, Solve);
        return Snapshot(resolved.Choices);
    }

    private EligibilityResult QualifyInitialCandidate(ContentElement candidate, Selection selection, BuildView preview,
        BuildEvaluationIntent intent, EligibilityResult rule, ValidatedFighterRootContext? root)
    {
        return BuildCandidateQualification.Evaluate(candidate, selection, preview, intent, true, rule,
            (element, feat, snapshot, _) =>
            {
                var level = root is not null && snapshot.Occurrences.Any(occurrence =>
                    occurrence.Path == root.Occurrence && occurrence.Element.Id == root.Entry.ClassElementId)
                    ? CharacterClassLevelContext.Resolve(root)?.CharacterLevel : null;
                var scores = _pack.Elements.Values.Where(item => item.Property<AbilityProperty>() is not null)
                    .ToDictionary(item => item.Id, item =>
                    {
                        var ability = snapshot.Abilities.SingleOrDefault(value => value.Id == item.Property<AbilityProperty>()!.Prefix);
                        return ability is { IsFallback: false, Issue: null, CalculationIssues.Count: 0 } ? ability.Score : null;
                    }, StringComparer.Ordinal);
                var features = snapshot.Occurrences.Where(occurrence => occurrence.Element.Type == "feature")
                    .Select(occurrence => occurrence.Element.Id).Distinct(StringComparer.Ordinal)
                    .ToDictionary(id => id, _ => (bool?)true, StringComparer.Ordinal);
                var occurrences = snapshot.Occurrences.Where(occurrence => occurrence.Element.Property<FeatDefinitionProperty>() is not null)
                    .Select(occurrence => new FighterFeatQualification.AcquiredFeat(occurrence.Element.Id, true)).ToArray();
                var result = FighterFeatQualification.Evaluate(element.Id, feat, "any", level, scores, features, occurrences);
                return result.State == FeatPrerequisiteEvaluator.State.Eligible ? EligibilityResult.Eligible
                    : new(result.State == FeatPrerequisiteEvaluator.State.Unmet ? EligibilityState.Unmet : EligibilityState.Unresolved,
                        Array.AsReadOnly(result.Reasons.Select(reason => Reason(reason.Code,
                            reason.State == FeatPrerequisiteEvaluator.State.Unmet ? "The feat's requirements are not met."
                                : "The feat's requirements cannot yet be verified.", new("element", element.Id, null))).ToArray()));
            }, IsRepeatableTrainingFeat);
    }

    private BuildView EvaluateInitialMigrationCore(BuildEvaluationIntent intent, ValidatedFighterRootContext? root,
        IReadOnlySet<string>? disabled)
    {
        var progression = root is null ? null : AdvancementLifecycle().ProjectFighterProgression(root);
        var entry = progression is null ? null : root!.Entry;
        var graph = new BuildOccurrenceGraph(_pack, intent, 2, entry, progression, disabled, IsRepeatableTrainingFeat);
        void Apply()
        {
            graph.Apply(Content.CharacterElementId, Content.CharacterElementId, 0);
            if (entry is not null && graph.Occurrences.Any(occurrence => occurrence.Path == root!.Occurrence))
            {
                foreach (var grant in progression!.Grants)
                {
                    graph.Apply(grant.ElementId,
                        $"{root!.Occurrence}/progression/{entry.EntryId}/class-level:{grant.GrantingClassLevel}/{grant.ElementId}", 1);
                }
            }
        }
        Apply();
        foreach (var offer in RootOffers())
        {
            if (intent.OptionOverrides.GetValueOrDefault(offer.Offer.Id,
                    offer.Offer.DefaultEnabled ?? _pack.Elements[offer.Offer.TargetElementId].OptionDefault ?? false))
            {
                graph.Apply(offer.Offer.TargetElementId, $"{Content.CharacterElementId}/option/{offer.Offer.Id}", 1);
            }
        }
        graph.ExcludeDuplicateOccurrences();
        if (graph.Excluded.Count > 0)
        {
            graph.Clear();
            Apply();
        }
        var inputIssue = InputIssue(intent.AbilityGeneration, intent.Inputs,
            graph.Occurrences.Where(occurrence => occurrence.Element.Property<AbilityProperty>() is not null)
                .Select(occurrence => occurrence.Element.Property<AbilityProperty>()!.Prefix).ToArray());
        var collected = BuildContributionSet.Collect(intent, _pack, graph.Occurrences, 2, progression, entry, inputIssue);
        var abilities = collected.AbilityDefinitions.Select(occurrence =>
        {
            var definition = occurrence.Element.Property<AbilityProperty>()!;
            return new BuildStatisticCalculation.Ability(occurrence.Element.Id, definition.Prefix, definition.Maximum,
                inputIssue is null && intent.Inputs.ContainsKey(definition.Prefix));
        }).ToArray();
        var calculation = new BuildStatisticCalculation(collected.Contributions, abilities, [], new HashSet<string>(),
            new HashSet<string>(), (id, _, _) => id == "hit-points" ? new(true, null) : default);
        var projection = BuildCalculationProjection.Project(intent, collected, calculation, _pack, inputIssue);
        return new(BuildSelectionProjection.Project(intent, _pack, graph, 2, IsRepeatableTrainingFeat),
            projection.Abilities, projection.Statistics, [], [], false, false, [], null, [], [], [], [], [], [])
        {
            Occurrences = Array.AsReadOnly(graph.Occurrences.Select(occurrence => (occurrence.Path, occurrence.Element)).ToArray())
        };
    }
}

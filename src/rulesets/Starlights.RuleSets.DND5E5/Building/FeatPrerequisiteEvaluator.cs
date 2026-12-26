using Starlights.RuleSets.DND5E5.Content;
using Starlights.Modules.Characters.Domain.Building.Computation;
using Starlights.RuleSets.Core.Progression;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Evaluates feat prerequisites without treating unavailable dependencies as false or zero.</summary>
internal static class FeatPrerequisiteEvaluator
{
    internal sealed record DecisionEvidence(
        string DecisionId, string CandidateId, OccurrenceKey Owner, IReadOnlySet<OccurrenceKey> Occurrences);
    internal enum State
    {
        Eligible,
        Unmet,
        Unresolved
    }

    /// <summary>
    /// Evaluates against independently resolved Character values. Callers must exclude the
    /// candidate's own dependent effects and represent cycles or unavailable values as null.
    /// An absent dictionary key is unresolved, not evidence that a score or feature is absent.
    /// </summary>
    internal static State Evaluate(
        FeatDefinitionProperty.Requirement requirement,
        int? characterLevel,
        IReadOnlyDictionary<string, int?> abilityScores,
        IReadOnlyDictionary<string, bool?> features,
        DecisionEvidence? evidence)
    {
        return requirement.Kind switch
        {
            "none" => State.Eligible,
            "character-level" => CharacterLevel(characterLevel, requirement.Minimum!.Value, evidence),
            "ability-score" => Compare(
                abilityScores.TryGetValue(requirement.ElementId!, out var score) ? score : null,
                requirement.Minimum!.Value),
            "feature" => Feature(features.TryGetValue(requirement.ElementId!, out var present) ? present : null),
            "all" => All(requirement.Terms.Select(term => Evaluate(term, characterLevel, abilityScores, features, evidence))),
            "any" => Any(requirement.Terms.Select(term => Evaluate(term, characterLevel, abilityScores, features, evidence))),
            _ => State.Unresolved
        };
    }

    private static State Compare(int? actual, int minimum)
    {
        return actual is null ? State.Unresolved : actual >= minimum ? State.Eligible : State.Unmet;
    }

    private static State CharacterLevel(int? level, int minimum, DecisionEvidence? evidence)
    {
        if (evidence is null)
        {
            return State.Unresolved;
        }
        var result = CharacterLevelRequirementEvaluator.Evaluate(
            new(new LevelSubject.CharacterLevel(), minimum), evidence.Owner, level,
            evidence.Occurrences, []);
        return result.State switch
        {
            LevelRequirementState.Satisfied => State.Eligible,
            LevelRequirementState.NotSatisfied => State.Unmet,
            _ => State.Unresolved
        };
    }

    private static State Feature(bool? present)
    {
        return present is null ? State.Unresolved : present.Value ? State.Eligible : State.Unmet;
    }

    private static State All(IEnumerable<State> terms)
    {
        var values = terms.ToArray();
        return values.Contains(State.Unmet) ? State.Unmet
            : values.Length == 0 || values.Contains(State.Unresolved) ? State.Unresolved : State.Eligible;
    }

    private static State Any(IEnumerable<State> terms)
    {
        var values = terms.ToArray();
        return values.Contains(State.Eligible) ? State.Eligible
            : values.Length == 0 || values.Contains(State.Unresolved) ? State.Unresolved : State.Unmet;
    }
}

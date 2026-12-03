using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Evaluates feat prerequisites without treating unavailable dependencies as false or zero.</summary>
internal static class FeatPrerequisiteEvaluator
{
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
        IReadOnlyDictionary<string, bool?> features)
    {
        return requirement.Kind switch
        {
            "none" => State.Eligible,
            "character-level" => Compare(characterLevel, requirement.Minimum!.Value),
            "ability-score" => Compare(
                abilityScores.TryGetValue(requirement.ElementId!, out var score) ? score : null,
                requirement.Minimum!.Value),
            "feature" => Feature(features.TryGetValue(requirement.ElementId!, out var present) ? present : null),
            "all" => All(requirement.Terms.Select(term => Evaluate(term, characterLevel, abilityScores, features))),
            "any" => Any(requirement.Terms.Select(term => Evaluate(term, characterLevel, abilityScores, features))),
            _ => State.Unresolved
        };
    }

    private static State Compare(int? actual, int minimum)
    {
        return actual is null ? State.Unresolved : actual >= minimum ? State.Eligible : State.Unmet;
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

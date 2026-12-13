using Starlights.RuleSets.Core.Progression;

namespace Starlights.Modules.Characters.Domain.Building.Computation;

/// <summary>Evaluates neutral level requirements for Character building.</summary>
public static class CharacterLevelRequirementEvaluator
{
    /// <summary>Evaluates the requirement against the supplied Character and occurrence evidence.</summary>
    public static LevelRequirementResult Evaluate(LevelRequirement requirement, OccurrenceKey origin,
        int? characterLevel, IReadOnlySet<OccurrenceKey> occurrences, IReadOnlyList<ProgressionBinding> bindings)
    {
        ArgumentNullException.ThrowIfNull(requirement);
        ArgumentNullException.ThrowIfNull(requirement.Subject);
        ArgumentNullException.ThrowIfNull(origin);
        ArgumentNullException.ThrowIfNull(occurrences);
        ArgumentNullException.ThrowIfNull(bindings);
        if (!occurrences.Contains(origin))
        {
            return new(LevelRequirementState.Unresolved, requirement.Subject, origin, null, null);
        }
        ProgressionResolution resolution = requirement.Subject switch
        {
            LevelSubject.CharacterLevel => characterLevel is null
                ? new(ProgressionResolutionState.Unresolved, null, null)
                : new(ProgressionResolutionState.Resolved, null, characterLevel),
            LevelSubject.CurrentOrNearest nearest => CharacterProgressionResolver.Resolve(origin, nearest.Key, occurrences, bindings),
            _ => throw new ArgumentException("Unsupported level subject.", nameof(requirement))
        };
        var state = resolution.State switch
        {
            ProgressionResolutionState.Invalid => LevelRequirementState.Invalid,
            ProgressionResolutionState.Unresolved => LevelRequirementState.Unresolved,
            _ => resolution.Level >= requirement.Minimum ? LevelRequirementState.Satisfied : LevelRequirementState.NotSatisfied
        };
        return new(state, requirement.Subject, origin, resolution.OwnerOccurrence, resolution.Level);
    }
}

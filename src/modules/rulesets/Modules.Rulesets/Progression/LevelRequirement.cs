namespace Starlights.RuleSets.Core.Progression;

/// <summary>Identifies a neutral subject for a level requirement.</summary>
public abstract record LevelSubject
{
    private LevelSubject() { }

    /// <summary>The independently supplied Character-wide level.</summary>
    public sealed record CharacterLevel : LevelSubject;

    /// <summary>A named progression on the origin or its nearest ancestor.</summary>
    public sealed record CurrentOrNearest : LevelSubject
    {
        /// <summary>Creates a named progression subject.</summary>
        public CurrentOrNearest(string key)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            Key = key;
        }

        /// <summary>Gets the ordinal progression key.</summary>
        public string Key { get; }
    }
}

/// <summary>A minimum level tested against an explicit subject.</summary>
public sealed record LevelRequirement(LevelSubject Subject, int Minimum);

/// <summary>Outcome and evidence for a level requirement.</summary>
public sealed record LevelRequirementResult(
    LevelRequirementState State, LevelSubject Subject, OccurrenceKey Origin,
    OccurrenceKey? ResolvedOwner, int? Actual);

/// <summary>Distinguishes satisfied, unmet and unavailable or invalid evidence.</summary>
public enum LevelRequirementState
{
    /// <summary>The subject is available and meets the threshold.</summary>
    Satisfied,
    /// <summary>The subject is available and below the threshold.</summary>
    NotSatisfied,
    /// <summary>The subject cannot be established.</summary>
    Unresolved,
    /// <summary>The supplied progression evidence is invalid.</summary>
    Invalid
}

/// <summary>Evaluates neutral level subjects without ruleset-specific class interpretation.</summary>
public static class LevelRequirementEvaluator
{
    /// <summary>Evaluates the requirement against the supplied Character level and occurrence graph.</summary>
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
            LevelSubject.CurrentOrNearest nearest => ProgressionResolver.Resolve(origin, nearest.Key, occurrences, bindings),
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

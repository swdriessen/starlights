namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>
/// Describes whether a candidate or recorded answer currently satisfies its requirements.
/// </summary>
public enum EligibilityState
{
    /// <summary>The candidate satisfies all supported requirements.</summary>
    Eligible,

    /// <summary>A known requirement is not currently satisfied.</summary>
    Unmet,

    /// <summary>A required input or dependency cannot currently be evaluated.</summary>
    Unresolved
}

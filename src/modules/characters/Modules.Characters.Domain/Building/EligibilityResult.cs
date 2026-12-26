namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>
/// Reports candidate eligibility independently from application and calculation.
/// </summary>
public sealed record EligibilityResult(EligibilityState State, IReadOnlyList<EligibilityReason> Reasons)
{
    /// <summary>Gets the result for an eligible candidate.</summary>
    public static EligibilityResult Eligible { get; } = new(EligibilityState.Eligible, []);
}

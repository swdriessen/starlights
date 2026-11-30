using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// A concise authored reminder, not an executed gameplay action.
/// </summary>
public sealed record SheetEntry(string Name, string? Description, string? Usage, string Id = "")
{
    /// <summary>
    /// Gets the exact granting occurrences, independently of display text.
    /// </summary>
    public IReadOnlyList<string> Sources { get; init; } = [];

    /// <summary>
    /// Gets reasons that prevent this individual reminder from being fully resolved.
    /// </summary>
    public IReadOnlyList<EligibilityReason> CalculationIssues { get; init; } = [];

    /// <summary>
    /// Gets whether the reminder name itself contains a calculated value.
    /// </summary>
    public bool NameDependsOnCalculation { get; init; }

    /// <summary>
    /// Gets whether any reminder field contains a calculated value.
    /// </summary>
    public bool DependsOnCalculation { get; init; }
}

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// Represents an interpreted Selection Rule with its required answer count.
/// </summary>
/// <param name="Id">The stable local Rule identity.</param>
/// <param name="OptionType">The type selector, when present.</param>
/// <param name="OptionIds">The ordered exact identity selectors.</param>
/// <param name="Count">The required number of answers.</param>
/// <param name="Requirement">The interpreted Requirement, when present.</param>
public sealed record SelectionContentRule(string Id, string? OptionType, IReadOnlyList<string> OptionIds,
    int Count, RequirementDeclaration? Requirement = null)
    : ContentRule(Id, "selection", null, OptionType, OptionIds, null, false, Requirement);

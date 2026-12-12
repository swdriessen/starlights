using Starlights.RuleSets.Core.Content.Rules.Selection;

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
    : ContentRule(Id, "selection", null, OptionType, OptionIds, null, false, Requirement)
{
    /// <summary>The optional authored progression-based count declaration.</summary>
    public ProgressionSelectionCount? CountByProgression { get; init; }

    /// <summary>The count resolution for this occurrence, including an unavailable reason.</summary>
    public ProgressionSelectionCountResult? CountResolution { get; init; }

    /// <summary>The count used by this occurrence.</summary>
    public int? EffectiveCount => CountByProgression is null ? Count : CountResolution?.Count;
}

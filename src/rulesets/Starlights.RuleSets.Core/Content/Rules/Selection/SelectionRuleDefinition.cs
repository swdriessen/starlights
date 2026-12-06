using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Rules.Selection;

/// <summary>
/// Declares a Selection from either a type label or exact Element identities.
/// </summary>
/// <param name="Id">The stable local Rule identity.</param>
/// <param name="OptionType">The declared type selector, when present.</param>
/// <param name="OptionIds">The ordered exact identity selectors.</param>
/// <param name="Count">The declared number of answers.</param>
/// <param name="Requirement">The unevaluated Requirement, when present.</param>
public sealed record SelectionRuleDefinition(string Id, string? OptionType, IReadOnlyList<string> OptionIds,
    int Count, JsonElement? Requirement = null) : ContentRuleDefinition(Id, Requirement)
{
    /// <inheritdoc />
    public override string Kind => "selection";
}

using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Rules.Selection;

/// <summary>
/// Declares a Selection from a validated Element predicate.
/// </summary>
/// <param name="Id">The stable local Rule identity.</param>
/// <param name="OptionType">The declared type selector, when present.</param>
/// <param name="OptionIds">The ordered exact identity selectors.</param>
/// <param name="Count">The declared number of answers.</param>
/// <param name="Requirement">The unevaluated Requirement, when present.</param>
public sealed record SelectionRuleDefinition(string Id, string? OptionType, IReadOnlyList<string> OptionIds,
    int Count, JsonElement? Requirement = null) : ContentRuleDefinition(Id, Requirement)
{
    private SelectionExpression? _expression;
    private string? _expressionOptionType;
    private string[]? _expressionOptionIds;

    /// <summary>Gets the optional progression-bound count declaration.</summary>
    public ProgressionSelectionCount? CountByProgression { get; init; }

    /// <summary>
    /// Gets the complete predicate, including compound expressions.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public SelectionExpression Expression
    {
        get => _expression is not null
            && string.Equals(_expressionOptionType, OptionType, StringComparison.Ordinal)
            && _expressionOptionIds!.SequenceEqual(OptionIds, StringComparer.Ordinal)
                ? _expression
                : SelectionExpression.FromLegacy(OptionType, OptionIds);
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _expression = value;
            _expressionOptionType = OptionType;
            _expressionOptionIds = OptionIds.ToArray();
        }
    }

    /// <inheritdoc />
    public override string Kind => "selection";
}

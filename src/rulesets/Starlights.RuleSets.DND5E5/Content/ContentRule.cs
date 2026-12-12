using Starlights.RuleSets.Core.Content.Rules.Selection;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// The validated bounded Grant, Selection or numeric Rule contract.
/// </summary>
public record ContentRule(string Id, string Kind, string? Target, string? OptionType,
    IReadOnlyList<string> OptionIds, string? Value, bool RequiresArmor,
    RequirementDeclaration? Requirement = null)
{
    private SelectionExpression? _expression;
    private string? _expressionOptionType;
    private string[]? _expressionOptionIds;

    /// <summary>
    /// Gets the Selection predicate, adapting legacy and internally generated selectors.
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

    internal bool IsProficiencyChoice { get; init; }
}

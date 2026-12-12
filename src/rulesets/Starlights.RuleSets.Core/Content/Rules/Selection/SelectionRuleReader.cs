using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Rules.Selection;

/// <summary>
/// Parses the shared Selection selector without matching candidates or recording answers.
/// </summary>
public sealed class SelectionRuleReader : IContentRuleReader
{
    /// <inheritdoc />
    public string Kind => "selection";

    /// <inheritdoc />
    public ContentRuleDefinition Read(JsonElement declaration)
    {
        RuleDeclaration.Fields(declaration, "id", "kind", "target", "options", "count", "countByProgression", "operation", "value", "requirement");
        RuleDeclaration.ValidateKind(declaration, Kind);
        var fields = declaration.EnumerateObject().Select(property => property.Name).ToArray();
        if (fields.Distinct(StringComparer.Ordinal).Count() != fields.Length)
        {
            throw RuleDeclaration.Invalid();
        }
        if (declaration.TryGetProperty("countByProgression", out var progressionCount)
            && declaration.TryGetProperty("count", out _))
        {
            throw RuleDeclaration.Invalid();
        }
        if (!declaration.TryGetProperty("options", out var options))
        {
            throw RuleDeclaration.Invalid();
        }
        var expression = SelectionExpression.Read(options);
        var optionType = options.TryGetProperty("type", out var declaredType) ? declaredType.GetString() : null;
        var ids = options.TryGetProperty("ids", out var declaredIds)
            ? declaredIds.EnumerateArray().Select(id => id.GetString()!).ToArray()
            : Array.Empty<string>();

        return new SelectionRuleDefinition(RuleDeclaration.Text(declaration, "id"), optionType,
            Array.AsReadOnly(ids), RuleDeclaration.Count(declaration), RuleDeclaration.Requirement(declaration))
        {
            Expression = expression,
            CountByProgression = progressionCount.ValueKind == JsonValueKind.Undefined
                ? null : ProgressionSelectionCount.Read(progressionCount)
        };
    }
}

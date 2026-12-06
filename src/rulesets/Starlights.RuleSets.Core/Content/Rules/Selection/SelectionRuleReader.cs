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
        RuleDeclaration.Fields(declaration, "id", "kind", "target", "options", "count", "operation", "value", "requirement");
        RuleDeclaration.ValidateKind(declaration, Kind);
        var options = declaration.GetProperty("options");
        RuleDeclaration.Fields(options, "type", "ids");
        var optionType = RuleDeclaration.OptionalText(options, "type");
        var ids = options.TryGetProperty("ids", out var declaredIds)
            ? declaredIds.EnumerateArray().Select(id => id.GetString() ?? throw RuleDeclaration.Invalid()).ToArray()
            : Array.Empty<string>();
        if ((optionType is null) == (ids.Length == 0))
        {
            throw RuleDeclaration.Invalid();
        }

        return new SelectionRuleDefinition(RuleDeclaration.Text(declaration, "id"), optionType,
            Array.AsReadOnly(ids), RuleDeclaration.Count(declaration), RuleDeclaration.Requirement(declaration));
    }
}

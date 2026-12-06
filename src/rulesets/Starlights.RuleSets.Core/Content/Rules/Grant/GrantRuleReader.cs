using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Rules.Grant;

/// <summary>
/// Parses the shared Grant declaration without resolving or applying its target.
/// </summary>
public sealed class GrantRuleReader : IContentRuleReader
{
    /// <inheritdoc />
    public string Kind => "grant";

    /// <inheritdoc />
    public ContentRuleDefinition Read(JsonElement declaration)
    {
        RuleDeclaration.Fields(declaration, "id", "kind", "target", "options", "operation", "value", "requirement");
        RuleDeclaration.ValidateKind(declaration, Kind);
        return new GrantRuleDefinition(RuleDeclaration.Text(declaration, "id"),
            RuleDeclaration.Text(declaration, "target"), RuleDeclaration.Requirement(declaration));
    }
}

using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Rules;

/// <summary>
/// Retains a structurally identified Rule whose kind is not shared with the common reader.
/// </summary>
/// <param name="Id">The stable local Rule identity.</param>
/// <param name="RuleKind">The unsupported registered or future Rule kind.</param>
/// <param name="Declaration">The cloned original Rule declaration.</param>
public sealed record UnevaluatedContentRuleDefinition(string Id, string RuleKind, JsonElement Declaration)
    : ContentRuleDefinition(Id, RuleDeclaration.Requirement(Declaration))
{
    /// <inheritdoc />
    public override string Kind => RuleKind;
}

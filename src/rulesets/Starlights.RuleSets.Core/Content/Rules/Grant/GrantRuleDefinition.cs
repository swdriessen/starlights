using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Rules.Grant;

/// <summary>
/// Declares an explicit Element reference to grant.
/// </summary>
/// <param name="Id">The stable local Rule identity.</param>
/// <param name="Target">The exact referenced Element identity.</param>
/// <param name="Requirement">The unevaluated Requirement, when present.</param>
public sealed record GrantRuleDefinition(string Id, string Target, JsonElement? Requirement = null)
    : ContentRuleDefinition(Id, Requirement)
{
    /// <inheritdoc />
    public override string Kind => "grant";
}

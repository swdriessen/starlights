using System.Text.Json;
using Starlights.RuleSets.Core.Content.Components;

namespace Starlights.RuleSets.Core.Content.Rules;

/// <summary>
/// Represents a shared Rule definition without interpreting its optional Requirement.
/// </summary>
/// <param name="Id">The stable local Rule identity.</param>
/// <param name="Requirement">The cloned, unevaluated Requirement declaration, when present.</param>
public abstract record ContentRuleDefinition(string Id, JsonElement? Requirement)
    : IContentElementComponent
{
    /// <summary>
    /// Gets the registered Rule kind.
    /// </summary>
    public abstract string Kind { get; }
}

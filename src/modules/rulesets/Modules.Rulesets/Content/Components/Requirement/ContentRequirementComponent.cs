using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Components;

/// <summary>
/// Retains a structured Element Requirement without assigning Ruleset-specific meaning.
/// </summary>
/// <param name="Declaration">The cloned structured Requirement declaration.</param>
public sealed record ContentRequirementComponent(JsonElement Declaration) : IContentElementComponent;

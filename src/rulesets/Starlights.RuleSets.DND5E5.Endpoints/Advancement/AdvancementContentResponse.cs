using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>The exact saved Character content pin.</summary>
public sealed record AdvancementContentResponse(
    [property: JsonRequired] string PackId,
    [property: JsonRequired] string PackVersion,
    [property: JsonRequired] string CharacterElementId);

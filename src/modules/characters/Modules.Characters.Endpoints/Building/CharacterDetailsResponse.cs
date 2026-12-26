using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Optional personal details; null and empty values remain distinct.</summary>
public sealed record CharacterDetailsResponse(
    [property: JsonRequired] string? Concept,
    [property: JsonRequired] string? Appearance,
    [property: JsonRequired] string? Personality,
    [property: JsonRequired] string? Backstory);

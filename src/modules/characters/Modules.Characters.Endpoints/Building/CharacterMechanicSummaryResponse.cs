using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Declaration-only summary of one validated mechanic.</summary>
public sealed record CharacterMechanicSummaryResponse(
    [property: JsonRequired] string Id,
    [property: JsonRequired] string Kind,
    [property: JsonRequired] string Summary);

using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Declaration-only summary of one offered decision.</summary>
public sealed record CharacterDecisionSummaryResponse(
    [property: JsonRequired] string Id,
    [property: JsonRequired] string Name,
    [property: JsonRequired] int? Count);

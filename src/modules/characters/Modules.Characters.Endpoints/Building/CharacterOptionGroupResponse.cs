using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>A content-defined group of explicitly offered Character Options.</summary>
public sealed record CharacterOptionGroupResponse(
    [property: JsonRequired] string Id,
    [property: JsonRequired] string Name,
    [property: JsonRequired] IReadOnlyList<CharacterOptionOfferResponse> Offers);

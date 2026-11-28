using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>A Source authorized by pinned content and its optional selection state.</summary>
public sealed record CharacterSourceResponse(
    [property: JsonRequired] string Id,
    [property: JsonRequired] string Name,
    [property: JsonRequired] bool Selected);

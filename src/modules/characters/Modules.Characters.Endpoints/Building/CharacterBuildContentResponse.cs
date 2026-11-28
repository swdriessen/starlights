using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Identifies the exact immutable content pin used by a build projection.</summary>
public sealed record CharacterBuildContentResponse(
    [property: JsonRequired] string PackId,
    [property: JsonRequired] string PackVersion,
    [property: JsonRequired] string CharacterElementId);

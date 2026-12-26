using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Projects the persisted stage and optional personal details.</summary>
public sealed record CharacterNavigationResponse(
    [property: JsonRequired] string LastStageId,
    [property: JsonRequired] string LastStageStatus,
    [property: JsonRequired] CharacterDetailsResponse Details);

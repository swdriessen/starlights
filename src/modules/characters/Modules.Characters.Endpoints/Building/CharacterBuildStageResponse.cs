using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>One Ruleset-provided stage and its current status.</summary>
public sealed record CharacterBuildStageResponse(
    [property: JsonRequired] string Id,
    [property: JsonRequired] string Label,
    [property: JsonRequired] string State,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Reasons,
    [property: JsonRequired] IReadOnlyList<CharacterBuildSectionResponse> Sections);

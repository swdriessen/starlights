using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>A stable safe diagnostic returned for an authorized Character.</summary>
public sealed record CharacterReasonResponse(
    [property: JsonRequired] string Code,
    [property: JsonRequired] string Message,
    [property: JsonRequired] CharacterReasonSubjectResponse Subject,
    [property: JsonRequired] IReadOnlyList<CharacterReasonSubjectResponse> Dependencies);

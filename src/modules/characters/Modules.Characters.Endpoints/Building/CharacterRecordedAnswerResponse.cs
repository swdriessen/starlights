using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>One retained answer and its current active, invalid or dormant status.</summary>
public sealed record CharacterRecordedAnswerResponse(
    [property: JsonRequired] string DecisionId,
    [property: JsonRequired] string AnswerId,
    [property: JsonRequired] string State,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Reasons);

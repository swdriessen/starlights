using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Identifies a decision, input, calculation, or operation involved in a diagnostic.</summary>
public sealed record CharacterReasonSubjectResponse(
    [property: JsonRequired] string Kind,
    [property: JsonRequired] string Id,
    [property: JsonRequired] string? OriginId);

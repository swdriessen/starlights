using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>
/// Revision-checked request to save optional personal details.
/// </summary>
public sealed record SaveCharacterDetailsRequest(
    [property: JsonRequired] long ExpectedRevision,
    Guid OperationId,
    [property: JsonRequired] string? Concept,
    [property: JsonRequired] string? Appearance,
    [property: JsonRequired] string? Personality,
    [property: JsonRequired] string? Backstory) : ICharacterEditRequest;

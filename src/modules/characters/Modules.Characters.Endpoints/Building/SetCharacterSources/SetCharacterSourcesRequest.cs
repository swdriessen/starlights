using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>
/// Revision-checked request to set the optional candidate Source filter.
/// </summary>
public sealed record SetCharacterSourcesRequest(
    [property: JsonRequired] long ExpectedRevision,
    Guid OperationId,
    [property: JsonRequired] string[] SourceIds) : ICharacterEditRequest;

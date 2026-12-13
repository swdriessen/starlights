using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>
/// Revision-checked request to change or clear one offered Character Option.
/// </summary>
public sealed record SetCharacterOptionRequest(
    [property: JsonRequired] long ExpectedRevision,
    Guid OperationId,
    [property: JsonRequired] string OfferId,
    [property: JsonRequired] bool? Override) : ICharacterEditRequest;

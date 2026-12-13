using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>
/// Revision-checked request to save the last-used Ruleset-provided stage.
/// </summary>
public sealed record SaveCharacterNavigationRequest(
    [property: JsonRequired] long ExpectedRevision,
    Guid OperationId,
    [property: JsonRequired] string LastStageId) : ICharacterEditRequest;

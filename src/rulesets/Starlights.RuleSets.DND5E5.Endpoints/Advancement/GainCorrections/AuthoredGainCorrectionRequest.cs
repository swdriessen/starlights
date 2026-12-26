using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// A revision-qualified request to replace one accepted authored gain.
/// </summary>
public sealed record AuthoredGainCorrectionRequest(
    [property: JsonRequired] Guid OperationId, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] CharacterContentBinding ExpectedContent, [property: JsonRequired] Guid GainId,
    [property: JsonRequired] string Method, [property: JsonRequired] int? RawInput)
    : ICharacterCapabilityEditRequest
{
    internal AuthoredGainCorrectionPayload.RequestIntent Intent()
    {
        return new(OperationId, ExpectedRevision, ExpectedContent, GainId, Method, RawInput);
    }
}

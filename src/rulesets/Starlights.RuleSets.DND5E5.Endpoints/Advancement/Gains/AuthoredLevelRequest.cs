using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>
/// A revision-qualified authored level intent.
/// </summary>
public sealed record AuthoredLevelRequest(
    [property: JsonRequired] Guid OperationId, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] CharacterContentBinding ExpectedContent, [property: JsonRequired] Guid EntryId,
    [property: JsonRequired] int TargetLevel,
    [property: JsonRequired] IReadOnlyList<AuthoredHitPointPreviewPayload.GainIntent> NewGains)
    : ICharacterCapabilityEditRequest
{
    internal AuthoredHitPointPreviewPayload.RequestIntent Intent()
    {
        return new(OperationId, ExpectedRevision, ExpectedContent, EntryId, TargetLevel, NewGains);
    }
}

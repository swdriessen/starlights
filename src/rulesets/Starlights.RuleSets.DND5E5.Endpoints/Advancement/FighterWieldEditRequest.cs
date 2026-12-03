using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>Atomically selects a weapon role and a permitted set of hands.</summary>
public sealed record FighterWieldEditRequest(
    [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] CharacterContentBinding ExpectedContent,
    [property: JsonRequired] Guid OperationId,
    [property: JsonRequired] string? WeaponOwnedItemId,
    [property: JsonRequired] IReadOnlyList<string>? HandIds) : ICharacterCapabilityEditRequest
{
    Guid ICharacterEditRequest.OperationId => OperationId != Guid.Empty ? OperationId
        : throw new ArgumentException("A valid operation identity is required.", "request");

    long ICharacterEditRequest.ExpectedRevision => ExpectedRevision is >= 0 and < long.MaxValue ? ExpectedRevision
        : throw new ArgumentException("A valid expected revision is required.", "request");

    internal FighterWieldCommand Command()
    {
        return new(WeaponOwnedItemId, HandIds);
    }
}

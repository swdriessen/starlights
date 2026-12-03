using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>Explicitly removes one retained hand allocation.</summary>
public sealed record FighterClearWieldEditRequest(
    [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] CharacterContentBinding ExpectedContent,
    [property: JsonRequired] Guid OperationId,
    [property: JsonRequired] string OwnedItemId) : ICharacterCapabilityEditRequest
{
    Guid ICharacterEditRequest.OperationId => OperationId != Guid.Empty ? OperationId
        : throw new ArgumentException("A valid operation identity is required.", "request");

    long ICharacterEditRequest.ExpectedRevision => ExpectedRevision is >= 0 and < long.MaxValue ? ExpectedRevision
        : throw new ArgumentException("A valid expected revision is required.", "request");

    internal FighterClearWieldIntentCommand Command()
    {
        return new(OwnedItemId);
    }
}

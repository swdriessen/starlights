using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>A revision- and pin-qualified explicit Fighter level edit.</summary>
public sealed record FighterAdvancementEditRequest(
    [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] CharacterContentBinding ExpectedContent,
    [property: JsonRequired] Guid OperationId,
    [property: JsonRequired] Guid EntryId,
    [property: JsonRequired] int TargetClassLevel,
    [property: JsonRequired] IReadOnlyList<FighterFixedGainRequest> NewGains) : ICharacterCapabilityEditRequest
{
    // The coordinator reads the operation identity before receipt lookup and the
    // revision afterwards. Keep the public raw wire fields unchanged for the
    // canonical fingerprint, while allowing this DND adapter to map these two
    // validation failures to its own typed 400 without changing the neutral seam.
    Guid ICharacterEditRequest.OperationId
        => OperationId != Guid.Empty ? OperationId
            : throw new ArgumentException("A valid operation identity is required.", "request");

    long ICharacterEditRequest.ExpectedRevision
        => ExpectedRevision is >= 0 and < long.MaxValue ? ExpectedRevision
            : throw new ArgumentException("A valid expected revision is required.", "request");

    internal bool TryCreateCommand(out FighterLevelCommand? command)
    {
        command = null;
        // Keep semantic validation inside the coordinator/provider acceptance path.
        // A well-formed changed payload with a reused operation ID must reach receipt
        // comparison before target level, entry or gain eligibility are evaluated.
        if (NewGains is null || NewGains.Any(gain => gain is null || gain.Method != FixedGainMethod.Fixed))
        {
            return false;
        }

        command = new FighterLevelCommand(EntryId, TargetClassLevel,
            Array.AsReadOnly(NewGains.Select(gain =>
                new FighterAdvancementLifecycle.FixedGainIntent(
                    gain.ClassLevel, FighterAdvancementFacts.HitPointGainMethod.Fixed)).ToArray()));
        return true;
    }
}

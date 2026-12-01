using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>A revision- and pin-qualified edit with the complete ordered Hit Point gain intent.</summary>
public sealed record FighterHitPointLevelEditRequest(
    [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] CharacterContentBinding ExpectedContent,
    [property: JsonRequired] Guid OperationId,
    [property: JsonRequired] Guid EntryId,
    [property: JsonRequired] int TargetClassLevel,
    [property: JsonRequired] IReadOnlyList<FighterHitPointGainRequest> NewGains) : ICharacterCapabilityEditRequest
{
    Guid ICharacterEditRequest.OperationId
        => OperationId != Guid.Empty ? OperationId
            : throw new ArgumentException("A valid operation identity is required.", "request");

    long ICharacterEditRequest.ExpectedRevision
        => ExpectedRevision is >= 0 and < long.MaxValue ? ExpectedRevision
            : throw new ArgumentException("A valid expected revision is required.", "request");

    internal bool TryCreateCommand(bool allowApplicationRoll, out FighterGainEditCommand? command)
    {
        command = null;
        if (NewGains is null || NewGains.Any(gain => gain is null
            || (gain.Method == FighterHitPointGainMethod.Fixed && gain.RawInput is not null)
            || (gain.Method == FighterHitPointGainMethod.ApplicationRoll
                && (gain.RawInput is not null || !allowApplicationRoll))
            || (gain.Method == FighterHitPointGainMethod.PhysicalRoll
                && gain.RawInput is not (>= 1 and <= 10))))
        {
            return false;
        }

        command = new FighterGainEditCommand(
            EntryId,
            TargetClassLevel,
            Array.AsReadOnly(NewGains.Select(gain => new FighterAdvancementLifecycle.HitPointGainIntent(
                gain.ClassLevel,
                gain.Method switch
                {
                    FighterHitPointGainMethod.Fixed => FighterAdvancementFacts.HitPointGainMethod.Fixed,
                    FighterHitPointGainMethod.ApplicationRoll => FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll,
                    FighterHitPointGainMethod.PhysicalRoll => FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll,
                    _ => throw new ArgumentOutOfRangeException(nameof(NewGains))
                },
                gain.RawInput)).ToArray()));
        return true;
    }

    internal bool HasApplicationRoll
        => NewGains?.Any(gain => gain.Method == FighterHitPointGainMethod.ApplicationRoll) == true;
}

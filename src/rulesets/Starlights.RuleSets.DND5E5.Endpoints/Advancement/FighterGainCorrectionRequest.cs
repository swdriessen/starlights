using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>A revision- and pin-qualified correction of one stable later-level Hit Point gain.</summary>
public sealed record FighterGainCorrectionRequest(
    [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] CharacterContentBinding ExpectedContent,
    [property: JsonRequired] Guid OperationId,
    [property: JsonRequired] Guid GainId,
    [property: JsonRequired] FighterHitPointGainMethod Method,
    [property: JsonRequired] int? RawInput) : ICharacterCapabilityEditRequest
{
    Guid ICharacterEditRequest.OperationId
        => OperationId != Guid.Empty ? OperationId
            : throw new ArgumentException("A valid operation identity is required.", "request");

    long ICharacterEditRequest.ExpectedRevision
        => ExpectedRevision is >= 0 and < long.MaxValue ? ExpectedRevision
            : throw new ArgumentException("A valid expected revision is required.", "request");

    internal bool TryCreateCommand(bool allowApplicationRoll, out FighterHitPointGainCorrectionCommand? command)
    {
        command = null;
        if (GainId == Guid.Empty
            || (Method == FighterHitPointGainMethod.Fixed && RawInput is not null)
            || (Method == FighterHitPointGainMethod.ApplicationRoll
                && (RawInput is not null || !allowApplicationRoll))
            || (Method == FighterHitPointGainMethod.PhysicalRoll
                && RawInput is not (>= 1 and <= 10)))
        {
            return false;
        }

        command = new FighterHitPointGainCorrectionCommand(
            OperationId,
            GainId,
            Method switch
            {
                FighterHitPointGainMethod.Fixed => FighterAdvancementFacts.HitPointGainMethod.Fixed,
                FighterHitPointGainMethod.ApplicationRoll => FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll,
                FighterHitPointGainMethod.PhysicalRoll => FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll,
                _ => throw new ArgumentOutOfRangeException(nameof(Method))
            },
            RawInput);
        return true;
    }
}

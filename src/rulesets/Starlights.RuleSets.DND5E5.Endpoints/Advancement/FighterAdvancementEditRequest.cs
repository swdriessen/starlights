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
    internal bool TryCreateCommand(out FighterLevelCommand? command)
    {
        command = null;
        if (ExpectedRevision is < 0 or long.MaxValue || ExpectedContent is null
            || OperationId == Guid.Empty || EntryId == Guid.Empty
            || TargetClassLevel is < 1 or > 20 || NewGains is null
            || NewGains.Any(gain => gain is null || gain.ClassLevel is < 2 or > 20
                || gain.Method != FixedGainMethod.Fixed)
            || NewGains.Select(gain => gain.ClassLevel).Distinct().Count() != NewGains.Count)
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

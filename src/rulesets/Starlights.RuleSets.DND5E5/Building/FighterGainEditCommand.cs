namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Supplies the complete explicit gain intents for one Fighter level edit.</summary>
public sealed record FighterGainEditCommand(
    Guid EntryId,
    int TargetClassLevel,
    IReadOnlyList<FighterAdvancementLifecycle.HitPointGainIntent> NewGains);

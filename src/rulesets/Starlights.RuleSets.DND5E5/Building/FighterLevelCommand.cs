namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Supplies the explicit fixed-gain intents for one Fighter level edit.</summary>
public sealed record FighterLevelCommand(
    Guid EntryId,
    int TargetClassLevel,
    IReadOnlyList<FighterAdvancementLifecycle.FixedGainIntent> NewGains);

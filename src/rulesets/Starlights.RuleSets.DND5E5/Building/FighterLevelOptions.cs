namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Fixed gain choices and dormant levels for one Fighter target.</summary>
public sealed record FighterLevelOptions(
    Guid EntryId,
    int CurrentClassLevel,
    int TargetClassLevel,
    IReadOnlyList<int> RestoredClassLevels,
    IReadOnlyList<FighterFixedGainOption> RequiredNewGains);

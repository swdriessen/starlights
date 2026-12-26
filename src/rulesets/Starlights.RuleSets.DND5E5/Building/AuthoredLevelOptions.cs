namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Content-backed options for changing one retained active class entry.</summary>
public sealed record AuthoredLevelOptions(Guid EntryId, int CurrentLevel, int TargetLevel,
    IReadOnlyList<int> AllowedLevels, int Die, int Fixed, string Target, string Modifier,
    IReadOnlyList<AuthoredHitPointGain> RestoredGains, IReadOnlyList<int> RequiredNewLevels);

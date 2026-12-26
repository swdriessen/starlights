namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Changes one active authored class level using explicit new gain inputs.</summary>
public sealed record AuthoredLevelCommand(Guid EntryId, int TargetLevel, IReadOnlyList<AuthoredGainIntent> NewGains);

/// <summary>An explicit fixed or physical gain for one newly attained level.</summary>
public sealed record AuthoredGainIntent(int AttainedLevel, string Kind, int RawInput);

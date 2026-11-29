namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>One previously unattained Fighter level and its pinned fixed gain.</summary>
public sealed record FighterFixedGainOption(int ClassLevel, int RawInput);

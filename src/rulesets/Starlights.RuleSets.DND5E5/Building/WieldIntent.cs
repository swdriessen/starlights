namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Retained hand allocation for one owned item, independent of the current weapon role.</summary>
public sealed record WieldIntent(string OwnedItemId, IReadOnlyList<string> HandIds);

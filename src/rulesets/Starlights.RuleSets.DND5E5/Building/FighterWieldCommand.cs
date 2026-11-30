namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Atomically changes the current weapon role and its selected hand set.</summary>
public sealed record FighterWieldCommand(string? WeaponOwnedItemId, IReadOnlyList<string>? HandIds);

/// <summary>Explicitly removes one retained hand allocation without changing the weapon role.</summary>
public sealed record FighterClearWieldIntentCommand(string OwnedItemId);

/// <summary>Signals a rejected DND wield edit.</summary>
public sealed class FighterWieldEditException(bool invalidInput) : Exception("The requested wield intent is unavailable.")
{
    /// <summary>Gets whether the wire input was malformed rather than unavailable.</summary>
    public bool InvalidInput { get; } = invalidInput;
}

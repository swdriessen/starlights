using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Availability and computed attacks for explicit D&amp;D weapon allocations.</summary>
public sealed record AuthoredWeaponView(
    IReadOnlyList<AuthoredWeaponOffer> Offers,
    IReadOnlyList<AuthoredWeaponAllocation> Allocations,
    IReadOnlyList<AuthoredWeaponAttack> Attacks,
    IReadOnlyList<EligibilityReason> Issues);

/// <summary>An owned item's currently selectable uses.</summary>
public sealed record AuthoredWeaponOffer(
    string OwnedItemId, string State, IReadOnlyList<EligibilityReason> Reasons,
    IReadOnlyList<AuthoredWeaponUse> Uses);

/// <summary>An authored use and its permitted hand sets.</summary>
public sealed record AuthoredWeaponUse(string UseId, string Label, IReadOnlyList<IReadOnlyList<string>> HandSets);

/// <summary>A retained allocation and its current validity.</summary>
public sealed record AuthoredWeaponAllocation(
    string OwnedItemId, string UseId, IReadOnlyList<string> HandIds, bool Valid,
    IReadOnlyList<EligibilityReason> Reasons);

/// <summary>One resolved or unresolved explicitly allocated attack.</summary>
public sealed record AuthoredWeaponAttack(
    string OwnedItemId, string UseId, string Name, string State, int? ToHit, string? Damage,
    IReadOnlyList<EligibilityReason> Issues, IReadOnlyList<AuthoredWeaponAlternative> Alternatives);

/// <summary>A qualified conditional effect, not a change to ordinary damage.</summary>
public sealed record AuthoredWeaponAlternative(string Kind, string Source, string Condition, string Description);

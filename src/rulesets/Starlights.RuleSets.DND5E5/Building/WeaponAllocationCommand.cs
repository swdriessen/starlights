namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Atomically replaces the complete explicit weapon allocation set.</summary>
public sealed record WeaponAllocationCommand(WeaponAllocationFacts Allocations);

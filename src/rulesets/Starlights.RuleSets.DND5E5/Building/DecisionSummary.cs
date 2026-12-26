namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Summarizes one validated Selection declaration without applying it.
/// </summary>
public sealed record DecisionSummary(string Id, string Name, int? Count);

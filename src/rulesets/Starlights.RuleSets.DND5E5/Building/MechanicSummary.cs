namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Summarizes one validated mechanic declaration without projecting calculated effects.
/// </summary>
public sealed record MechanicSummary(string Id, string Kind, string Summary);

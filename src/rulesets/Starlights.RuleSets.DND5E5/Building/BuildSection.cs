namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Associates server-projected content with one Ruleset-owned build stage.
/// </summary>
public sealed record BuildSection(
    string Id,
    string Kind,
    IReadOnlyList<string> DecisionIds,
    IReadOnlyList<string> AbilityIds,
    IReadOnlyList<string> OfferIds);

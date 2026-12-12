namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Replaces or clears one validated numeric feat decision.</summary>
public sealed record NumericFeatDecisionCommand(string DecisionId, IReadOnlyList<NumericFeatIncrease> Increases);

/// <summary>An authored Ability target and its requested increase.</summary>
public sealed record NumericFeatIncrease(string AbilityId, int Amount);

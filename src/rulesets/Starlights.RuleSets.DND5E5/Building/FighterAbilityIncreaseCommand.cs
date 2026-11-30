namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Supplies a requested numeric child decision for one Fighter feat occurrence.</summary>
public sealed record FighterAbilityIncreaseCommand(
    string SelectionId,
    string FeatId,
    string ChildDecisionId,
    IReadOnlyList<FighterAdvancementFacts.AbilityIncrease> Increases);

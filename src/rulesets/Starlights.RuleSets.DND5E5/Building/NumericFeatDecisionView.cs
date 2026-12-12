using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>A numeric feat opportunity and its retained or calculated result.</summary>
public sealed record NumericFeatDecisionView(
    string DecisionId, string FeatId, string FeatName, string Origin, string State,
    int Maximum, IReadOnlyList<NumericFeatAbilityTarget> Abilities,
    IReadOnlyList<FeatDefinitionProperty.AbilityOption> Options,
    IReadOnlyList<NumericFeatIncrease> Increases, IReadOnlyList<FeatAbilityContribution> Contributions);

/// <summary>An authored Ability target available to a numeric feat.</summary>
public sealed record NumericFeatAbilityTarget(string Id, string Name);

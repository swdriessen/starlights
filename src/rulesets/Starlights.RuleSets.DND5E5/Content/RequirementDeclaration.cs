namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// Represents one supported, structured DND5E5 prerequisite declaration.
/// </summary>
public abstract record RequirementDeclaration;

/// <summary>
/// Requires an explicitly recorded Character input for a declared Ability prefix.
/// </summary>
/// <param name="AbilityPrefix">The exact declared Ability input prefix.</param>
/// <param name="AtLeast">The minimum required input.</param>
public sealed record AbilityInputRequirement(string AbilityPrefix, int AtLeast) : RequirementDeclaration;

/// <summary>
/// Requires an independently evaluated Character statistic to meet a threshold.
/// </summary>
/// <param name="StatisticId">The exact declared statistic identifier.</param>
/// <param name="AtLeast">The minimum required statistic value.</param>
public sealed record StatisticValueRequirement(string StatisticId, int AtLeast) : RequirementDeclaration;

/// <summary>Requires a minimum level for a neutral, explicit progression subject.</summary>
public sealed record MinimumLevelRequirement(Starlights.RuleSets.Core.Progression.LevelRequirement Requirement)
    : RequirementDeclaration;

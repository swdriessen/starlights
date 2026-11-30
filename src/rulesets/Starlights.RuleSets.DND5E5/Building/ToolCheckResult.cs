namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Ordinary Ability check using an individual tool and an independently applicable skill.</summary>
internal sealed record ToolCheckResult(int? Bonus, bool ToolProficient, bool SkillProficient,
    bool HasAdvantage, IReadOnlyList<string> ProficiencySources);

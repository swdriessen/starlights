using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// The current build decisions and independently evaluated mechanics.
/// </summary>
public sealed record BuildView(IReadOnlyList<Selection> Selections, IReadOnlyList<AbilityResult> Abilities,
    IReadOnlyList<Statistic> Statistics, IReadOnlyList<Attack> Attacks, IReadOnlyList<SheetEntry> Entries,
    bool BuildComplete, bool SheetReady, IReadOnlyList<int> AbilityInputOptions, int? PointsSpent,
    IReadOnlyList<SourceView> Sources, IReadOnlyList<CharacterOptionGroupView> CharacterOptionGroups,
    IReadOnlyList<RecordedAnswer> RetainedAnswers, IReadOnlyList<EligibilityReason> CompletionIssues,
    IReadOnlyList<EligibilityReason> ReadinessIssues, IReadOnlyList<BuildStage> Stages)
{
    internal IReadOnlyList<(string Path, ContentElement Element)> Occurrences { get; init; } = [];

    /// <summary>Individual effective tool proficiencies and all active granting occurrences.</summary>
    public IReadOnlyList<ToolProficiency> ToolProficiencies { get; init; } = [];

    /// <summary>
    /// Gets numeric feat contributions computed from this exact view.
    /// </summary>
    public IReadOnlyList<FeatAbilityContribution> FeatAbilityContributions { get; init; } = [];
}

/// <summary>An individual proficiency, with non-stacking sources retained for attribution.</summary>
public sealed record ToolProficiency(string ElementId, string Name, IReadOnlyList<string> Sources);

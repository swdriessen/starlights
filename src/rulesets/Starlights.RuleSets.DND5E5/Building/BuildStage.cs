using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Describes one ordered DND5E5 build stage and its Ruleset-owned sections.
/// </summary>
public sealed record BuildStage(
    string Id,
    string Label,
    string State,
    IReadOnlyList<EligibilityReason> Reasons,
    IReadOnlyList<BuildSection> Sections);

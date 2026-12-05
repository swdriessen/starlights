namespace Starlights.RuleSets.DND5E5.Building.Migration;

/// <summary>
/// Bounded source conclusion with a precise issue path. For writer-compatible results,
/// Facts preserves key presence, empty lists, ordered answers and explicit Source restrictions.
/// SourceExcluded is root context, not a command to activate it. Mastery key presence is
/// read from Facts.Choices, never inferred from projected answer rows.
/// </summary>
public sealed record FighterSourceClassification(
    FighterSourceDisposition Disposition,
    string Code,
    string Path,
    BuildFacts? Facts = null,
    bool SourceExcluded = false);

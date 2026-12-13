using Starlights.RuleSets.Core.Content.Rules.Selection;
using Starlights.RuleSets.Core.Progression;

namespace Starlights.Modules.Characters.Domain.Building.Computation;

/// <summary>Evaluates a progression-based Selection count for Character building.</summary>
public static class CharacterProgressionSelectionCountEvaluator
{
    /// <summary>Resolves the applicable threshold from the owner's progression evidence.</summary>
    public static ProgressionSelectionCountResult Resolve(ProgressionSelectionCount count, OccurrenceKey owner,
        IReadOnlySet<OccurrenceKey> occurrences, IReadOnlyList<ProgressionBinding> bindings)
    {
        var progression = CharacterProgressionResolver.Resolve(owner, count.Progression, occurrences, bindings);
        if (progression.State != ProgressionResolutionState.Resolved)
        {
            return new(null, progression.State == ProgressionResolutionState.Invalid
                ? ProgressionSelectionCountReason.InvalidProgression
                : ProgressionSelectionCountReason.MissingProgression);
        }
        var threshold = count.Thresholds.LastOrDefault(item => item.AtLeast <= progression.Level);
        return threshold is null
            ? new(null, ProgressionSelectionCountReason.NoApplicableThreshold)
            : new(threshold.Count, null);
    }
}

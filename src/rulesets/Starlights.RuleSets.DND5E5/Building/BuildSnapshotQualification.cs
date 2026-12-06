using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Building;

internal static class BuildSnapshotQualification
{
    internal static BuildView Evaluate(BuildEvaluationIntent intent, Func<IReadOnlySet<string>?, BuildView> evaluateCore)
    {
        var baseline = evaluateCore(null);
        var disabled = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (path, element) in baseline.Occurrences)
        {
            foreach (var rule in element.Rules.Where(rule => rule.Kind == "grant" && rule.Requirement is not null))
            {
                var rulePath = $"{path}/{rule.Id}";
                var preview = evaluateCore(new HashSet<string>([rulePath], StringComparer.Ordinal));
                var result = BuildRequirementEvaluation.Evaluate(rule.Requirement, preview, intent.Inputs,
                    new("occurrence", element.Id, path));
                if (result.State != EligibilityState.Eligible)
                {
                    disabled.Add(rulePath);
                }
            }
        }
        return disabled.Count == 0 ? baseline : evaluateCore(disabled);
    }
}

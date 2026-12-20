using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

internal static class BuildSnapshotQualification
{
    internal static BuildView Evaluate(BuildEvaluationIntent intent,
        Func<IReadOnlySet<BuildOccurrenceGraph.RuleIdentity>?, RequirementDeclaration?, BuildView> evaluateCore,
        Func<RequirementDeclaration, BuildView, DiagnosticSubject, EligibilityResult>?
            evaluateRequirement = null)
    {
        var baseline = evaluateCore(null, null);
        var disabled = new HashSet<BuildOccurrenceGraph.RuleIdentity>();
        foreach (var (path, element) in baseline.Occurrences)
        {
            foreach (var rule in element.Rules.Where(rule => rule.Kind == "grant" && rule.Requirement is not null))
            {
                if (!baseline.OccurrencePaths.TryGetValue(path, out var owner))
                {
                    throw new InvalidOperationException("The conditional Grant owner is unavailable.");
                }
                var identity = new BuildOccurrenceGraph.RuleIdentity(owner, path, rule.Id);
                var preview = rule.Requirement is AbilityInputRequirement
                    ? baseline
                    : evaluateCore(new HashSet<BuildOccurrenceGraph.RuleIdentity>([identity]), rule.Requirement);
                var subject = new DiagnosticSubject("occurrence", element.Id, path);
                var result = evaluateRequirement is null
                    ? BuildRequirementEvaluation.Evaluate(rule.Requirement, preview, intent.Inputs, subject)
                    : evaluateRequirement(rule.Requirement!, preview, subject);
                if (result.State != EligibilityState.Eligible)
                {
                    disabled.Add(identity);
                }
            }
        }
        return disabled.Count == 0 ? baseline : evaluateCore(disabled, null);
    }
}

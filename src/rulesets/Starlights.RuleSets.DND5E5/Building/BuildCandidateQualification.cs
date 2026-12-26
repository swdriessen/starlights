using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

internal static class BuildCandidateQualification
{
    internal static EligibilityResult Evaluate(ContentElement candidate, Selection selection, BuildView preview,
        BuildEvaluationIntent intent, EligibilityResult ruleEligibility,
        Func<ContentElement, FeatDefinitionProperty, BuildView, BuildEvaluationIntent, EligibilityResult> qualifyFeat,
        Func<ContentElement, bool> repeatableTraining, bool includeAlreadyApplied = true,
        Func<RequirementDeclaration?, DiagnosticSubject, EligibilityResult>? evaluateRequirement = null)
    {
        if (ruleEligibility.State != EligibilityState.Eligible)
        {
            return ruleEligibility;
        }
        if (candidate.SourceId is null || !intent.SourceIds.Contains(candidate.SourceId, StringComparer.Ordinal))
        {
            return new(EligibilityState.Unmet,
                [new("candidate.source-excluded", "The candidate's Source is not selected for optional choices.",
                    new("source", candidate.SourceId ?? "unknown", null), [])]);
        }
        var existing = preview.Occurrences.FirstOrDefault(occurrence => occurrence.Element.Id == candidate.Id);
        if (includeAlreadyApplied && candidate.Property<ToolProficiencyProperty>() is null && !repeatableTraining(candidate)
            && candidate.Property<FeatDefinitionProperty>() is null && existing.Element is not null)
        {
            return new(EligibilityState.Unmet,
                [new("candidate.already-applied", "The candidate is already applied through another origin.",
                    new("element", candidate.Id, existing.Path), [])]);
        }
        var subject = new DiagnosticSubject("element", candidate.Id, null);
        var requirement = evaluateRequirement is null
            ? BuildRequirementEvaluation.Evaluate(candidate.Requirement, preview, intent.Inputs, subject)
            : evaluateRequirement(candidate.Requirement, subject);
        return requirement.State != EligibilityState.Eligible
            || candidate.Property<FeatDefinitionProperty>() is not { } feat
            ? requirement : qualifyFeat(candidate, feat, preview, intent);
    }
}

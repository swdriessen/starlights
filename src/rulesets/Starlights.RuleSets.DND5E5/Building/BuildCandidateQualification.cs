using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

internal static class BuildCandidateQualification
{
    internal static EligibilityResult Evaluate(ContentElement candidate, Selection selection, BuildView preview,
        BuildEvaluationIntent intent, bool successor, EligibilityResult ruleEligibility,
        Func<ContentElement, FeatDefinitionProperty, BuildView, BuildEvaluationIntent, EligibilityResult> qualifyFeat,
        Func<ContentElement, bool> repeatableTraining, bool includeAlreadyApplied = true)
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
        var existing = preview.Occurrences.FirstOrDefault(occurrence => occurrence.Element.Id == candidate.Id
            && !(successor && candidate.Type == "skill"
                && (selection.SelectionRule?.IsProficiencyChoice == true || occurrence.Path.StartsWith("dnd5e5-p1.", StringComparison.Ordinal))));
        if (includeAlreadyApplied && candidate.Property<ToolProficiencyProperty>() is null && !repeatableTraining(candidate)
            && !(successor && candidate.Property<FeatDefinitionProperty>() is not null) && existing.Element is not null)
        {
            return new(EligibilityState.Unmet,
                [new("candidate.already-applied", "The candidate is already applied through another origin.",
                    new("element", candidate.Id, existing.Path), [])]);
        }
        var requirement = BuildRequirementEvaluation.Evaluate(candidate.Requirement, preview, intent.Inputs,
            new("element", candidate.Id, null));
        return requirement.State != EligibilityState.Eligible || !successor
            || candidate.Property<FeatDefinitionProperty>() is not { } feat
            ? requirement : qualifyFeat(candidate, feat, preview, intent);
    }
}

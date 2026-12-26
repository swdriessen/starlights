using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Qualifies an individual feat against independently calculated, candidate-excluding context.
/// Runtime implementation support is evaluated separately.
/// </summary>
internal static class FeatQualification
{
    internal static Result Evaluate(
        string candidateId,
        FeatDefinitionProperty feat,
        string categoryScope,
        int? characterLevel,
        IReadOnlyDictionary<string, int?> abilityScores,
        IReadOnlyDictionary<string, bool?> features,
        IReadOnlyList<AcquiredFeat> otherOccurrences,
        FeatPrerequisiteEvaluator.DecisionEvidence? evidence)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(candidateId);
        ArgumentNullException.ThrowIfNull(feat);
        ArgumentNullException.ThrowIfNull(abilityScores);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(otherOccurrences);
        if (categoryScope is not ("any" or "fighting-style")
            || otherOccurrences.Any(occurrence => occurrence is null
                || string.IsNullOrWhiteSpace(occurrence.ElementId)))
        {
            throw new ArgumentException("Feat qualification requires a declared opportunity and valid independent occurrences.");
        }

        var reasons = new List<Reason>();
        if (evidence is null || !evidence.Occurrences.Contains(evidence.Owner)
            || evidence.CandidateId != candidateId)
        {
            return new(candidateId, categoryScope, characterLevel, FeatPrerequisiteEvaluator.State.Unresolved,
                [new(FeatPrerequisiteEvaluator.State.Unresolved, "feat.qualification-unavailable")], evidence);
        }
        if (categoryScope == "fighting-style" && feat.Category != "fighting-style")
        {
            reasons.Add(new(FeatPrerequisiteEvaluator.State.Unmet, "feat.category-unmet"));
        }

        var prerequisite = FeatPrerequisiteEvaluator.Evaluate(
            feat.Prerequisite, characterLevel, abilityScores, features, evidence);
        if (prerequisite != FeatPrerequisiteEvaluator.State.Eligible)
        {
            reasons.Add(new(prerequisite, "feat.prerequisite-" +
                (prerequisite == FeatPrerequisiteEvaluator.State.Unmet ? "unmet" : "unresolved")));
        }

        var matching = otherOccurrences.Where(occurrence => occurrence.ElementId == candidateId).ToArray();
        if (feat.Repeat.Kind == "once")
        {
            if (matching.Any(occurrence => occurrence.Active == true))
            {
                reasons.Add(new(FeatPrerequisiteEvaluator.State.Unmet, "feat.repeatability-unmet"));
            }
            else if (matching.Any(occurrence => occurrence.Active is null))
            {
                reasons.Add(new(FeatPrerequisiteEvaluator.State.Unresolved, "feat.repeatability-unresolved"));
            }
        }
        else if (feat.Repeat.Kind == "different-choice"
            && matching.Any(occurrence => occurrence.Active != false))
        {
            // The approved successor does not yet have the spell-list decision needed to
            // establish whether another distinct choice is available.
            reasons.Add(new(FeatPrerequisiteEvaluator.State.Unresolved, "feat.repeatability-unresolved"));
        }

        var state = reasons.Any(reason => reason.State == FeatPrerequisiteEvaluator.State.Unmet)
            ? FeatPrerequisiteEvaluator.State.Unmet
            : reasons.Count > 0 ? FeatPrerequisiteEvaluator.State.Unresolved : FeatPrerequisiteEvaluator.State.Eligible;
        return new(candidateId, categoryScope, characterLevel, state, Array.AsReadOnly(reasons.ToArray()), evidence);
    }

    internal sealed record AcquiredFeat(string ElementId, bool? Active);

    internal sealed record Reason(FeatPrerequisiteEvaluator.State State, string Code);

    internal sealed record Result(string CandidateId, string CategoryScope, int? CharacterLevel,
        FeatPrerequisiteEvaluator.State State, IReadOnlyList<Reason> Reasons,
        FeatPrerequisiteEvaluator.DecisionEvidence? Decision = null);
}

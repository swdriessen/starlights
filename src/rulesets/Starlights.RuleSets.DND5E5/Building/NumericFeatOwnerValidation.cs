using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

// Validates retained declaration identity, not current eligibility or transaction authority.
internal static class NumericFeatOwnerValidation
{
    internal static void Validate(ContentPack pack, CharacterContentBinding content,
        AuthoredAdvancementFacts advancement, NumericFeatDecisionFacts decisions)
    {
        foreach (var decision in decisions.Decisions)
        {
            ValidateDecision(pack, content, advancement, decision);
        }
    }

    internal static bool Supports(ContentElement element)
    {
        return element.Properties is [{ } property]
            && property is FeatDefinitionProperty
            {
                BenefitsComplete: true,
                AbilityIncrease: not null,
                Effects.Count: 0
            }
            && element.Rules.Count == 0
            && element.CharacterOptions.Count == 0;
    }

    private static void ValidateDecision(ContentPack pack, CharacterContentBinding content,
        AuthoredAdvancementFacts advancement, NumericFeatDecisionFacts.Decision decision)
    {
        if (pack.PackId != content.PackId || pack.Version != content.PackVersion
            || decision.Owner.RootElementId != content.CharacterElementId
            || !pack.Elements.TryGetValue(decision.Owner.RootElementId, out var owner))
        {
            throw Invalid();
        }
        var path = new List<AuthoredOwnerEdge>();
        var visited = new HashSet<string>(StringComparer.Ordinal) { owner.Id };
        var sawEntry = false;
        foreach (var edge in decision.Owner.Edges)
        {
            if (edge.Kind == "entry")
            {
                if (sawEntry || owner.Type != "class" || path.Count == 0
                    || path[^1].Kind != "answer" || edge.EntryId is not { } entryId)
                {
                    throw Invalid();
                }
                var matching = advancement.Entries.Where(entry => entry.EntryId == entryId).ToArray();
                if (matching.Length != 1 || matching[0].ClassElementId != owner.Id
                    || matching[0].OwnerEvidence is not { } evidence
                    || !evidence.Path.SamePath(new AuthoredOwnerPath(
                        content.CharacterElementId, path.Take(path.Count - 1).ToArray(), path[^1].Id)))
                {
                    throw Invalid();
                }
                sawEntry = true;
                continue;
            }
            if (edge.ElementId is null || edge.RuleId is null
                || owner.Type == "class" && !sawEntry
                || !pack.Elements.TryGetValue(edge.ElementId, out var target)
                || !visited.Add(target.Id))
            {
                throw Invalid();
            }
            var matches = edge.Kind switch
            {
                "grant" => owner.Rules.Count(rule => rule.Id == edge.RuleId && rule.Kind == "grant"
                    && rule.Target == target.Id),
                "option" when path.Count == 0 && !sawEntry => owner.CharacterOptions.SelectMany(group => group.Offers)
                    .Count(offer => offer.Id == edge.RuleId && offer.TargetElementId == target.Id),
                "answer" => owner.Rules.OfType<SelectionContentRule>()
                    .Count(rule => rule.Id == edge.RuleId && rule.Count > 0 && ContentPack.Matches(rule, target)),
                _ => 0
            };
            if (matches != 1)
            {
                throw Invalid();
            }
            path.Add(new(edge.Kind, edge.RuleId, target.Id));
            owner = target;
        }
        if (!Supports(owner)
            || owner.Property<FeatDefinitionProperty>()!.AbilityIncrease is not { } numeric
            || numeric.Id != decision.DecisionId
            || decision.Increases.Any(increase => !numeric.AbilityIds.Contains(increase.AbilityId, StringComparer.Ordinal))
            || !numeric.Options.Any(option => option.Count == decision.Increases.Count
                && decision.Increases.All(increase => increase.Amount == option.Amount)))
        {
            throw Invalid();
        }
    }

    private static InvalidSavedBuildCompositionException Invalid()
    {
        return new("The retained numeric feat decision conflicts with its pinned owner or declaration.");
    }
}

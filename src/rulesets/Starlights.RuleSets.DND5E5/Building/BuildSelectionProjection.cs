using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

internal static class BuildSelectionProjection
{
    internal static Selection[] Project(BuildEvaluationIntent intent, ContentPack pack, BuildOccurrenceGraph graph,
        int? f05Version, Func<ContentElement, bool> repeatableTraining)
    {
        return graph.Decisions.Select(decision =>
        {
            var answers = intent.Choices.GetValueOrDefault(decision.Id) ?? [];
            var options = pack.Elements.Values.Where(candidate => ContentPack.Matches(decision.Rule, candidate)
                && candidate.SourceId is not null && intent.SourceIds.Contains(candidate.SourceId, StringComparer.Ordinal)
                && (candidate.Property<ToolProficiencyProperty>() is not null || repeatableTraining(candidate)
                    || !graph.Occurrences.Any(occurrence => occurrence.Element.Id == candidate.Id
                        && !occurrence.Path.StartsWith(decision.Id + "/", StringComparison.Ordinal)
                        && !(f05Version == 2 && candidate.Type == "skill"
                            && (decision.Rule.IsProficiencyChoice || occurrence.Path.StartsWith("dnd5e5-p1.", StringComparison.Ordinal)))))).ToArray();
            return new Selection(decision.Id, $"{decision.Element.Name}: {decision.Rule.Id.Replace('-', ' ')}",
                decision.Rule.Count, answers, Array.AsReadOnly(options), options.Any(option => option.Property<PackageProperty>() is not null),
                decision.OriginId) { Declaration = decision.Rule };
        }).ToArray();
    }
}

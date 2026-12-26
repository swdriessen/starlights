using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

internal static class BuildCalculationProjection
{
    internal sealed record Result(IReadOnlyList<Statistic> Statistics, IReadOnlyList<AbilityResult> Abilities);

    internal static Result Project(BuildEvaluationIntent intent, BuildContributionSet collected,
        BuildStatisticCalculation calculation, ContentPack pack, string? inputIssue,
        Func<string, string, IEnumerable<string>>? sourceProjection = null,
        Func<string, IEnumerable<DiagnosticSubject>>? unresolvedSubjects = null)
    {
        var statistics = collected.Contributions.Select(pair =>
        {
            var value = calculation.Calculate(pair.Key);
            var issues = new List<EligibilityReason>();
            if (value is null)
            {
                var cycles = calculation.CycleStatistics;
                var dependencies = cycles.Contains(pair.Key)
                    ? cycles.Order(StringComparer.Ordinal).Select(id => new DiagnosticSubject("statistic", id, null)).ToArray()
                    : pair.Value.SelectMany(source => source.Dependencies)
                        .Where(reference => calculation.Calculate(reference) is null).Distinct(StringComparer.Ordinal)
                        .Select(id => new DiagnosticSubject("statistic", id, null)).ToArray();
                issues.Add(new(cycles.Contains(pair.Key) ? "calculation.cycle" : "calculation.unresolved",
                    "The statistic could not be calculated from the current independent inputs.",
                    new("statistic", pair.Key, null),
                    dependencies.Concat(unresolvedSubjects?.Invoke(pair.Key) ?? []).Distinct().ToArray()));
            }
            var sources = pair.Value.SelectMany(source =>
                sourceProjection?.Invoke(pair.Key, source.Source) ?? [source.Source])
                .Concat(collected.AbilityLimits.ContainsKey(pair.Key)
                    ? calculation.NumericContributions.Where(item =>
                        pack.Elements[item.AbilityElementId].Property<AbilityProperty>()!.Prefix + ".score" == pair.Key)
                        .Select(item => item.SourceOccurrenceId) : [])
                .Concat(collected.AbilityLimits.TryGetValue(pair.Key, out var maximum)
                    ? [$"DND5E5/maximum/{maximum}"] : Array.Empty<string>()).ToArray();
            return new Statistic(pair.Key, pair.Key.Replace('.', ' ').Replace('-', ' '), value,
                Array.AsReadOnly(sources), Array.AsReadOnly(issues.ToArray()));
        }).ToArray();
        var abilities = collected.AbilityDefinitions.Select(occurrence =>
        {
            var ability = occurrence.Element.Property<AbilityProperty>()!;
            var score = statistics.Single(statistic => statistic.Id == $"{ability.Prefix}.score");
            var modifier = statistics.Single(statistic => statistic.Id == $"{ability.Prefix}.modifier");
            return new AbilityResult(ability.Prefix, occurrence.Element.Name,
                intent.Inputs.TryGetValue(ability.Prefix, out var input) ? input : null,
                collected.AbilityBaseScores[ability.Prefix],
                calculation.Calculate($"{ability.Prefix}.score"), calculation.Calculate($"{ability.Prefix}.modifier"),
                calculation.OrdinaryScores.GetValueOrDefault($"{ability.Prefix}.score"), ability.Maximum,
                !intent.Inputs.ContainsKey(ability.Prefix),
                inputIssue ?? (intent.Inputs.ContainsKey(ability.Prefix) ? null : "Required ability assignment is missing; fallback is not an answer."),
                score.Sources, Array.AsReadOnly(score.CalculationIssues.Concat(modifier.CalculationIssues).Distinct().ToArray()));
        }).ToArray();
        return new(Array.AsReadOnly(statistics), Array.AsReadOnly(abilities));
    }
}

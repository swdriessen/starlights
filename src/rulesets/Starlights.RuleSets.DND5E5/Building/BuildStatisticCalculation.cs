using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.Core.Computation;
using Starlights.Modules.Characters.Domain.Building.Computation;

namespace Starlights.RuleSets.DND5E5.Building;

// Calculation-only kernel. No composition, advancement, baseline or acceptance authority.
internal sealed class BuildStatisticCalculation
{
    internal sealed record Ability(string ElementId, string Prefix, int Maximum, bool HasValidInput);
    internal readonly record struct Override(bool Handled, int? Value);

    private readonly IReadOnlyDictionary<string, Ability> _abilities;
    private readonly IReadOnlyList<FeatAbilityIncreaseCalculator.Increase> _increases;
    private readonly IReadOnlyList<NumericFeatAbilityCalculation.Increase> _authoredIncreases;
    private readonly IReadOnlySet<string> _unresolvedAbilities;
    private readonly IReadOnlySet<string> _minimumOne;
    private readonly IReadOnlySet<string> _unresolvedStatistics;
    private readonly Dictionary<string, int?> _ordinaryScores = new(StringComparer.Ordinal);
    private readonly List<FeatAbilityContribution> _numericContributions = [];
    private readonly CharacterStatisticDependencyEvaluator _evaluator;

    internal BuildStatisticCalculation(
        IReadOnlyDictionary<string, List<(string Value, string Source)>> contributions,
        IReadOnlyList<Ability> abilities,
        IReadOnlyList<FeatAbilityIncreaseCalculator.Increase> increases,
        IReadOnlySet<string> unresolvedAbilities,
        IReadOnlySet<string> minimumOne)
        : this(contributions.ToDictionary(pair => pair.Key, pair => pair.Value.Select(source =>
        {
            var expression = NumericExpression.Parse(source.Value);
            return new CompiledStatisticContribution(pair.Key, source.Source, NumericExpression.References(source.Value),
                calculate => expression.Evaluate(reference => calculate(reference)));
        }).ToList(), StringComparer.Ordinal), abilities, increases, unresolvedAbilities, minimumOne)
    {
    }

    internal BuildStatisticCalculation(
        IReadOnlyDictionary<string, List<CompiledStatisticContribution>> contributions,
        IReadOnlyList<Ability> abilities,
        IReadOnlyList<FeatAbilityIncreaseCalculator.Increase> increases,
        IReadOnlySet<string> unresolvedAbilities,
        IReadOnlySet<string> minimumOne,
        Func<string, string, Func<string, int?>, Override>? contributionOverride = null,
        IReadOnlySet<string>? unresolvedStatistics = null,
        IReadOnlyList<NumericFeatAbilityCalculation.Increase>? authoredIncreases = null)
    {
        _abilities = abilities.ToDictionary(ability => ability.Prefix + ".score", StringComparer.Ordinal);
        _increases = Array.AsReadOnly(increases.ToArray());
        _authoredIncreases = Array.AsReadOnly((authoredIncreases ?? []).ToArray());
        _unresolvedAbilities = unresolvedAbilities.ToHashSet(StringComparer.Ordinal);
        _minimumOne = minimumOne.ToHashSet(StringComparer.Ordinal);
        _unresolvedStatistics = (unresolvedStatistics ?? new HashSet<string>()).ToHashSet(StringComparer.Ordinal);
        var compiled = contributions.Values.SelectMany(items => items).Select(source =>
            contributionOverride is null ? source : new CompiledStatisticContribution(
                source.Output, source.Source, source.Dependencies, calculate =>
                {
                    var overridden = contributionOverride(source.Output, source.Source, calculate);
                    return overridden.Handled ? overridden.Value : source.Evaluate(calculate);
                })).ToArray();
        _evaluator = new(compiled, Finish);
    }

    internal IReadOnlySet<string> CycleStatistics => _evaluator.CycleStatistics;
    internal IReadOnlyDictionary<string, int?> OrdinaryScores => _ordinaryScores;
    internal IReadOnlyList<FeatAbilityContribution> NumericContributions => _numericContributions.AsReadOnly();

    internal int? Calculate(string id)
    {
        return _evaluator.Calculate(id);
    }

    private int? Finish(string id, int? total)
    {
        if (_unresolvedStatistics.Contains(id))
        {
            total = null;
        }
        if (_minimumOne.Contains(id) && total is not null)
        {
            total = Math.Max(1, total.Value);
        }
        if (_abilities.TryGetValue(id, out var ability))
        {
            _ordinaryScores[id] = total;
            total = total.HasValue ? Math.Min(total.Value, ability.Maximum) : null;
            var affecting = _increases.Where(increase =>
                increase.Abilities.Any(item => item.AbilityElementId == ability.ElementId)).ToArray();
            if (_unresolvedAbilities.Contains(ability.ElementId))
            {
                total = null;
            }
            if (affecting.Length > 0)
            {
                var calculated = FeatAbilityIncreaseCalculator.Calculate(
                    new Dictionary<string, int?> { [ability.ElementId] = ability.HasValidInput ? total : null }, affecting);
                total = calculated.Scores[ability.ElementId];
                _numericContributions.AddRange(calculated.Contributions
                    .Where(contribution => contribution.AbilityElementId == ability.ElementId)
                    .Select(contribution => new FeatAbilityContribution(contribution.SourceOccurrenceId,
                        contribution.AbilityElementId, contribution.Requested, contribution.Applied, contribution.Suppressed)));
            }
            var authored = _authoredIncreases.Where(increase => increase.AbilityId == ability.ElementId).ToArray();
            if (authored.Length > 0)
            {
                if (affecting.Length > 0)
                {
                    // This bounded implementation does not combine legacy and authored maximum policies.
                    total = null;
                }
                var calculated = NumericFeatAbilityCalculation.Calculate(
                    ability.ElementId, ability.HasValidInput ? total : null, authored);
                total = calculated.Score;
                _numericContributions.AddRange(calculated.Contributions);
            }
        }
        return total;
    }
}

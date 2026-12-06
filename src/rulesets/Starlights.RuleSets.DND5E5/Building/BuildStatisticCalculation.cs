using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

// Calculation-only kernel. No composition, advancement, baseline or acceptance authority.
internal sealed class BuildStatisticCalculation
{
    internal sealed record Ability(string ElementId, string Prefix, int Maximum, bool HasValidInput);
    internal readonly record struct Override(bool Handled, int? Value);

    private readonly IReadOnlyDictionary<string, IReadOnlyList<(string Value, string Source)>> _contributions;
    private readonly IReadOnlyDictionary<string, Ability> _abilities;
    private readonly IReadOnlyList<FeatAbilityIncreaseCalculator.Increase> _increases;
    private readonly IReadOnlySet<string> _unresolvedAbilities;
    private readonly Func<string, string, Func<string, int?>, Override>? _override;
    private readonly IReadOnlySet<string> _minimumOne;
    private readonly Dictionary<string, int?> _evaluated = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int?> _ordinaryScores = new(StringComparer.Ordinal);
    private readonly HashSet<string> _visiting = new(StringComparer.Ordinal);
    private readonly List<string> _stack = [];
    private readonly HashSet<string> _cycles = new(StringComparer.Ordinal);
    private readonly List<FeatAbilityContribution> _numericContributions = [];

    internal BuildStatisticCalculation(
        IReadOnlyDictionary<string, List<(string Value, string Source)>> contributions,
        IReadOnlyList<Ability> abilities,
        IReadOnlyList<FeatAbilityIncreaseCalculator.Increase> increases,
        IReadOnlySet<string> unresolvedAbilities,
        IReadOnlySet<string> minimumOne,
        Func<string, string, Func<string, int?>, Override>? contributionOverride = null)
    {
        _contributions = contributions.ToDictionary(pair => pair.Key,
            pair => (IReadOnlyList<(string, string)>)Array.AsReadOnly(pair.Value.ToArray()), StringComparer.Ordinal);
        _abilities = abilities.ToDictionary(ability => ability.Prefix + ".score", StringComparer.Ordinal);
        _increases = Array.AsReadOnly(increases.ToArray());
        _unresolvedAbilities = unresolvedAbilities.ToHashSet(StringComparer.Ordinal);
        _minimumOne = minimumOne.ToHashSet(StringComparer.Ordinal);
        _override = contributionOverride;
    }

    internal IReadOnlySet<string> CycleStatistics => _cycles;
    internal IReadOnlyDictionary<string, int?> OrdinaryScores => _ordinaryScores;
    internal IReadOnlyList<FeatAbilityContribution> NumericContributions => _numericContributions.AsReadOnly();

    internal int? Calculate(string id)
    {
        if (_evaluated.TryGetValue(id, out var value))
        {
            return value;
        }
        if (!_contributions.TryGetValue(id, out var sources))
        {
            return null;
        }
        if (!_visiting.Add(id))
        {
            var start = _stack.IndexOf(id);
            foreach (var cycleId in _stack.Skip(Math.Max(0, start)))
            {
                _cycles.Add(cycleId);
            }
            _cycles.Add(id);
            return null;
        }

        _stack.Add(id);
        int? total = 0;
        foreach (var source in sources)
        {
            var overridden = _override?.Invoke(id, source.Source, Calculate) ?? default;
            total += overridden.Handled
                ? overridden.Value
                : NumericExpression.Parse(source.Value).Evaluate(reference => Calculate(reference));
        }
        _visiting.Remove(id);
        _stack.RemoveAt(_stack.Count - 1);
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
        }
        _evaluated[id] = total;
        return total;
    }
}

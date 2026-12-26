using Starlights.RuleSets.Core.Computation;

namespace Starlights.Modules.Characters.Domain.Building.Computation;

/// <summary>Memoized, cycle-aware evaluation of Character statistic contributions.</summary>
public sealed class CharacterStatisticDependencyEvaluator
{
    private readonly IReadOnlyDictionary<string, IReadOnlyList<CompiledStatisticContribution>> _contributions;
    private readonly Func<string, int?, int?> _finish;
    private readonly Dictionary<string, int?> _evaluated = new(StringComparer.Ordinal);
    private readonly HashSet<string> _visiting = new(StringComparer.Ordinal);
    private readonly List<string> _stack = [];
    private readonly HashSet<string> _cycles = new(StringComparer.Ordinal);

    /// <summary>Creates an evaluator with a Ruleset-owned finalization callback.</summary>
    public CharacterStatisticDependencyEvaluator(IEnumerable<CompiledStatisticContribution> contributions,
        Func<string, int?, int?> finish)
    {
        ArgumentNullException.ThrowIfNull(contributions);
        _finish = finish ?? throw new ArgumentNullException(nameof(finish));
        _contributions = contributions.GroupBy(item => item.Output, StringComparer.Ordinal)
            .ToDictionary(group => group.Key,
                group => (IReadOnlyList<CompiledStatisticContribution>)Array.AsReadOnly(group.ToArray()),
                StringComparer.Ordinal);
    }

    /// <summary>Gets the statistics known to participate in a dependency cycle.</summary>
    public IReadOnlySet<string> CycleStatistics => _cycles;

    /// <summary>Calculates one statistic, preserving missing and cyclic dependencies.</summary>
    public int? Calculate(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        if (_evaluated.TryGetValue(id, out var cached))
        {
            return cached;
        }
        if (!_contributions.TryGetValue(id, out var sources))
        {
            return null;
        }
        if (!_visiting.Add(id))
        {
            var start = _stack.IndexOf(id);
            foreach (var cycle in _stack.Skip(Math.Max(0, start)))
            {
                _cycles.Add(cycle);
            }
            _cycles.Add(id);
            return null;
        }
        _stack.Add(id);
        int? total = 0;
        try
        {
            foreach (var source in sources)
            {
                var available = true;
                foreach (var dependency in source.Dependencies)
                {
                    if (Calculate(dependency) is null)
                    {
                        available = false;
                    }
                }
                int? ResolveDeclared(string dependency)
                {
                    if (!source.Dependencies.Contains(dependency, StringComparer.Ordinal))
                    {
                        throw new InvalidOperationException("A contribution requested an undeclared statistic dependency.");
                    }
                    return Calculate(dependency);
                }
                var value = available ? source.Evaluate(ResolveDeclared) : null;
                total = total is not null && value is not null ? checked(total.Value + value.Value) : null;
            }
            total = _finish(id, total);
            _evaluated[id] = total;
            return total;
        }
        finally
        {
            _stack.RemoveAt(_stack.Count - 1);
            _visiting.Remove(id);
        }
    }
}

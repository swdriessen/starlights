namespace Starlights.RuleSets.Core.Computation;

/// <summary>A trusted compiled contribution with explicitly declared statistic dependencies.</summary>
public sealed class CompiledStatisticContribution
{
    private readonly Func<Func<string, int?>, int?> _evaluate;

    /// <summary>Creates an immutable contribution.</summary>
    public CompiledStatisticContribution(string output, string source, IEnumerable<string> dependencies,
        Func<Func<string, int?>, int?> evaluate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(output);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentNullException.ThrowIfNull(dependencies);
        ArgumentNullException.ThrowIfNull(evaluate);
        var values = dependencies.ToArray();
        if (values.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("Statistic dependencies must be nonempty.", nameof(dependencies));
        }
        Output = output;
        Source = source;
        Dependencies = Array.AsReadOnly(values.Distinct(StringComparer.Ordinal).ToArray());
        _evaluate = evaluate;
    }

    /// <summary>Gets the output statistic.</summary>
    public string Output { get; }
    /// <summary>Gets the contribution's source identity.</summary>
    public string Source { get; }
    /// <summary>Gets the declared statistic references.</summary>
    public IReadOnlyList<string> Dependencies { get; }

    /// <summary>Evaluates using already resolved dependencies.</summary>
    public int? Evaluate(Func<string, int?> resolve)
    {
        return _evaluate(resolve);
    }
}

/// <summary>Memoized, cycle-aware evaluation of compiled statistic contributions.</summary>
public sealed class StatisticDependencyEvaluator
{
    private readonly IReadOnlyDictionary<string, IReadOnlyList<CompiledStatisticContribution>> _contributions;
    private readonly Func<string, int?, int?> _finish;
    private readonly Dictionary<string, int?> _evaluated = new(StringComparer.Ordinal);
    private readonly HashSet<string> _visiting = new(StringComparer.Ordinal);
    private readonly List<string> _stack = [];
    private readonly HashSet<string> _cycles = new(StringComparer.Ordinal);

    /// <summary>Creates an evaluator with a Ruleset-owned finalization callback.</summary>
    public StatisticDependencyEvaluator(IEnumerable<CompiledStatisticContribution> contributions,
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

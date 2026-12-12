using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Building;

// A bounded, request-local cache of pure projections. It never caches validation
// or transaction decisions and is active only where the D&D endpoint opts in.
internal static class BuildViewRequestCache
{
    private static readonly AsyncLocal<Cache?> _current = new();

    internal static IDisposable Begin()
    {
        var previous = _current.Value;
        _current.Value = new();
        return new Scope(previous);
    }

    internal static BuildView GetOrCreate(BuildRules rules, ICharacterComposition composition, Func<BuildView> evaluate)
    {
        var cache = _current.Value;
        if (cache is null || composition is not CharacterComposition typed)
        {
            return evaluate();
        }
        var payload = JsonSerializer.Serialize(typed);
        if (payload.Length > 1_000_000)
        {
            return evaluate();
        }
        var key = (rules, payload);
        lock (cache.Views)
        {
            if (cache.Views.TryGetValue(key, out var existing))
            {
                return existing;
            }
        }
        var result = evaluate();
        lock (cache.Views)
        {
            if (cache.Views.Count < 16)
            {
                cache.Views.TryAdd(key, result);
            }
        }
        return result;
    }

    private sealed class Cache
    {
        internal Dictionary<(BuildRules Rules, string Payload), BuildView> Views { get; } = new();
    }

    private sealed class Scope(Cache? previous) : IDisposable
    {
        public void Dispose()
        {
            _current.Value = previous;
        }
    }
}

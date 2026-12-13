using Starlights.RuleSets.Core.Progression;

namespace Starlights.Modules.Characters.Domain.Building.Computation;

/// <summary>Resolves progression evidence for Character building.</summary>
public static class CharacterProgressionResolver
{
    /// <summary>Resolves the nearest declaration after validating the occurrence ancestry.</summary>
    public static ProgressionResolution Resolve(
        OccurrenceKey origin, string key, IReadOnlySet<OccurrenceKey> occurrences,
        IReadOnlyList<ProgressionBinding> bindings)
    {
        ArgumentNullException.ThrowIfNull(origin);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(occurrences);
        ArgumentNullException.ThrowIfNull(bindings);
        if (bindings.Any(binding => binding is null))
        {
            throw new ArgumentException("A progression binding cannot be null.", nameof(bindings));
        }

        for (var current = origin; current is not null; current = current.Parent)
        {
            if (!occurrences.Contains(current))
            {
                return new(ProgressionResolutionState.Unresolved, current, null);
            }
        }

        for (var current = origin; current is not null; current = current.Parent)
        {
            var matches = bindings.Where(binding => binding.OwnerOccurrence == current
                && string.Equals(binding.Declaration.Key, key, StringComparison.Ordinal)).ToArray();
            if (matches.Length > 1)
            {
                return new(ProgressionResolutionState.Invalid, current, null);
            }
            if (matches.Length == 1)
            {
                var match = matches[0];
                if (match.Level is null)
                {
                    return new(ProgressionResolutionState.Unresolved, current, null);
                }
                if (match.Level < match.Declaration.Minimum || match.Level > match.Declaration.Maximum)
                {
                    return new(ProgressionResolutionState.Invalid, current, null);
                }
                return new(ProgressionResolutionState.Resolved, current, match.Level);
            }
        }
        return new(ProgressionResolutionState.Unresolved, null, null);
    }
}

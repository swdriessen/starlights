namespace Starlights.RuleSets.Core.Progression;

/// <summary>A named, bounded integral progression.</summary>
public sealed record ProgressionDeclaration
{
    /// <summary>Creates a declaration and validates its bounds.</summary>
    public ProgressionDeclaration(string key, int minimum, int maximum)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (minimum > maximum)
        {
            throw new ArgumentOutOfRangeException(nameof(maximum));
        }

        Key = key;
        Minimum = minimum;
        Maximum = maximum;
    }

    /// <summary>Gets the ordinal progression key.</summary>
    public string Key { get; }
    /// <summary>Gets the inclusive lower bound.</summary>
    public int Minimum { get; }
    /// <summary>Gets the inclusive upper bound.</summary>
    public int Maximum { get; }
}

/// <summary>A progression declaration and its possibly unavailable value at an occurrence.</summary>
public sealed record ProgressionBinding
{
    /// <summary>Creates a binding with an available or unavailable level.</summary>
    public ProgressionBinding(OccurrenceKey ownerOccurrence, ProgressionDeclaration declaration, int? level)
    {
        ArgumentNullException.ThrowIfNull(ownerOccurrence);
        ArgumentNullException.ThrowIfNull(declaration);
        OwnerOccurrence = ownerOccurrence;
        Declaration = declaration;
        Level = level;
    }

    /// <summary>Gets the owner of the declaration.</summary>
    public OccurrenceKey OwnerOccurrence { get; }
    /// <summary>Gets the bounded declaration.</summary>
    public ProgressionDeclaration Declaration { get; }
    /// <summary>Gets the level, or null when it is unavailable.</summary>
    public int? Level { get; }
}

/// <summary>The result of resolving the closest matching progression.</summary>
public sealed record ProgressionResolution(
    ProgressionResolutionState State, OccurrenceKey? OwnerOccurrence, int? Level);

/// <summary>Distinguishes available, missing and invalid progression evidence.</summary>
public enum ProgressionResolutionState
{
    /// <summary>A valid level was resolved.</summary>
    Resolved,
    /// <summary>The graph or required value is unavailable.</summary>
    Unresolved,
    /// <summary>Ambiguous or out-of-bounds evidence is invalid.</summary>
    Invalid
}

/// <summary>Resolves named progression values using actual occurrence ancestry.</summary>
public static class ProgressionResolver
{
    /// <summary>
    /// Resolves from the current occurrence toward the root without skipping a nearer declaration.
    /// </summary>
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

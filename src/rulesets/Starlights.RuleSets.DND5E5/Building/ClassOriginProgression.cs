using Starlights.RuleSets.Core.Progression;
using Starlights.Modules.Characters.Domain.Building.Computation;

namespace Starlights.RuleSets.DND5E5.Building;

// D&D owns the interpretation of class ancestors; Core only knows neutral ancestry.
internal static class ClassOriginProgression
{
    internal static ProgressionResolution Resolve(OccurrenceKey origin, string progressionKey,
        IReadOnlySet<OccurrenceKey> occurrences, IReadOnlySet<OccurrenceKey> classes,
        IReadOnlyList<ProgressionBinding> bindings)
    {
        for (var current = origin; current is not null; current = current.Parent)
        {
            if (!occurrences.Contains(current))
            {
                return new(ProgressionResolutionState.Unresolved, current, null);
            }
            if (classes.Contains(current))
            {
                return CharacterProgressionResolver.Resolve(current, progressionKey, occurrences,
                    bindings.Where(binding => binding.OwnerOccurrence == current).ToArray());
            }
        }
        return new(ProgressionResolutionState.Unresolved, null, null);
    }
}

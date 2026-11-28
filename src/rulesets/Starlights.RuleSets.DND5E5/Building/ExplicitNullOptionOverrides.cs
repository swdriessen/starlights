using System.Collections.ObjectModel;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Marks an explicit persisted null until BuildFacts can preserve it as invalid state.
/// </summary>
internal sealed class ExplicitNullOptionOverrides : ReadOnlyDictionary<string, bool>
{
    private ExplicitNullOptionOverrides() : base(new Dictionary<string, bool>())
    {
    }

    internal static ExplicitNullOptionOverrides Instance { get; } = new();
}

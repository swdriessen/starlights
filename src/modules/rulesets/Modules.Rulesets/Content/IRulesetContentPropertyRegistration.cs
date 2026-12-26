using Starlights.RuleSets.Core.Content.Components;

namespace Starlights.RuleSets.Core.Content;

/// <summary>
/// Registers readers for named properties owned by one Ruleset.
/// </summary>
public interface IRulesetContentPropertyRegistration : IRulesetContentRegistration
{
    /// <summary>
    /// Gets readers whose field names identify keys within an Element's properties object.
    /// </summary>
    /// <remarks>
    /// Readers apply only to this registered Ruleset, not to other owners or top-level fields.
    /// </remarks>
    IReadOnlyList<IContentElementComponentReader> PropertyReaders { get; }
}

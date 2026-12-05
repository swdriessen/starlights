namespace Starlights.RuleSets.DND5E5.Building.Migration;

/// <summary>
/// Independently determined source class authority.
/// </summary>
public enum SourceClassOrigin
{
    /// <summary>
    /// No independent conclusion about legacy authority.
    /// </summary>
    Unknown,

    /// <summary>
    /// Only the owner-scoped pinned composition is authoritative.
    /// </summary>
    CompositionOnly,

    /// <summary>
    /// A legacy class component is authoritative.
    /// </summary>
    Legacy,

    /// <summary>
    /// Legacy and pinned composition authorities coexist.
    /// </summary>
    Mixed
}

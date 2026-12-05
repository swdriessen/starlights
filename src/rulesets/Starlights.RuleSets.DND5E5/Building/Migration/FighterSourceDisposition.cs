namespace Starlights.RuleSets.DND5E5.Building.Migration;

/// <summary>
/// Classification only; no result authorizes a write or certifies historical provenance.
/// </summary>
public enum FighterSourceDisposition
{
    /// <summary>
    /// No safely supported conclusion; preserve the source without writing.
    /// </summary>
    UnresolvedNoWrite,

    /// <summary>
    /// Strict decoding or the exact source validator established a violation; no write.
    /// </summary>
    SourceInvalidNoWrite,

    /// <summary>
    /// No retained Fighter root establishes a Fighter; no write.
    /// </summary>
    NotApplicableNoWrite,

    /// <summary>
    /// Known declarations and retained transitions are compatible with the current writer.
    /// Target mapping, validation and owner approval remain separate prerequisites.
    /// </summary>
    WriterCompatible
}

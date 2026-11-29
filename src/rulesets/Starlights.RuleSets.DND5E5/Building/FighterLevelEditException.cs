namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Identifies a rejected Fighter level command without exposing saved Character details.
/// </summary>
public sealed class FighterLevelEditException : ArgumentException
{
    internal FighterLevelEditException(FailureKind kind)
        : base("The Fighter level edit cannot be applied.")
    {
        Kind = kind;
    }

    /// <summary>
    /// Gets the reason category for the DND adapter.
    /// </summary>
    public FailureKind Kind { get; }

    /// <summary>
    /// Distinguishes malformed level intent from an unavailable saved class entry.
    /// </summary>
    public enum FailureKind
    {
        /// <summary>
        /// The level or explicit fixed-gain intent is invalid.
        /// </summary>
        InvalidInput,

        /// <summary>
        /// The requested active Fighter entry does not exist.
        /// </summary>
        EntryUnavailable
    }
}

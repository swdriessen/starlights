namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Reports a numeric feat edit rejection without exposing saved Character data.
/// </summary>
public sealed class FighterNumericEditException(FighterNumericEditException.FailureKind kind)
    : ArgumentException("The numeric feat decision cannot be applied.")
{
    /// <summary>
    /// Gets the safe rejection category.
    /// </summary>
    public FailureKind Kind { get; } = kind;

    /// <summary>
    /// Identifies the rejected input or dependency.
    /// </summary>
    public enum FailureKind
    {
        /// <summary>The submitted increase set is not permitted by the declaration.</summary>
        InvalidInput,

        /// <summary>The selected parent or child is unavailable.</summary>
        DecisionUnavailable,

        /// <summary>The selected feat's required mechanics are not implemented.</summary>
        DependencyUnavailable
    }
}

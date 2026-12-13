namespace Starlights.RuleSets.Core.Content.Rules.Selection;

/// <summary>A resolved count or a structured reason that no count is available.</summary>
public sealed record ProgressionSelectionCountResult(int? Count, ProgressionSelectionCountReason? Reason);

/// <summary>Reasons a progression-bound Selection count cannot be resolved.</summary>
public enum ProgressionSelectionCountReason
{
    /// <summary>The applicable progression or its value is unavailable.</summary>
    MissingProgression,
    /// <summary>The applicable progression is ambiguous or invalid.</summary>
    InvalidProgression,
    /// <summary>No threshold applies to the resolved level.</summary>
    NoApplicableThreshold
}

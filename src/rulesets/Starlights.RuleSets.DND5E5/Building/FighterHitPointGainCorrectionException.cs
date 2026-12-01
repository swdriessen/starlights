namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Identifies a rejected one-gain correction without exposing saved Character details.</summary>
public sealed class FighterHitPointGainCorrectionException : ArgumentException
{
    internal FighterHitPointGainCorrectionException(FailureKind kind)
        : base("The Fighter Hit Point gain correction cannot be applied.")
    {
        Kind = kind;
    }

    /// <summary>Gets the reason category for the DND correction adapter.</summary>
    public FailureKind Kind { get; }

    /// <summary>Distinguishes invalid correction intent, unavailable targets and reused operation identities.</summary>
    public enum FailureKind
    {
        /// <summary>The operation identity, target identity, method or raw input is invalid.</summary>
        InvalidInput,

        /// <summary>The named gain is not a correctable Fighter class-level gain.</summary>
        GainUnavailable,

        /// <summary>The operation identity already links to a retained correction.</summary>
        OperationIdentityConflict
    }
}

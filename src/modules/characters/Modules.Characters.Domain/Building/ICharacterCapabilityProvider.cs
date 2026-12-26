namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>
/// Describes a Ruleset-owned capability provider without exposing its mechanics to Characters.
/// </summary>
public interface ICharacterCapabilityProvider
{
    /// <summary>Gets the exact advertised capability key.</summary>
    CharacterCapabilityKey Key { get; }

    /// <summary>Gets the expected raw bytes digest of the bound content pack.</summary>
    string ExpectedRawPackSha256 { get; }

    /// <summary>Gets the exact content interpreter type associated with this provider.</summary>
    Type InterpreterType { get; }

    /// <summary>Gets the exact composition type associated with this provider.</summary>
    Type CompositionType { get; }

    /// <summary>Gets the stable host mapping identity for the capability adapter.</summary>
    string AdapterId { get; }

    /// <summary>Gets the Ruleset-neutral composition reconciler implemented by this provider.</summary>
    ICharacterCompositionReconciler Reconciler { get; }
}

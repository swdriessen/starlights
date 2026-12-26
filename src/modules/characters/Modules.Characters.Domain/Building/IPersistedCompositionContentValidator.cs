namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>Validates persisted composition references against one exact immutable content pack.</summary>
public interface IPersistedCompositionContentValidator
{
    /// <summary>Gets the exact capability identity served by this validator.</summary>
    CharacterCapabilityKey Key { get; }

    /// <summary>Gets the exact composition runtime type accepted by this validator.</summary>
    Type CompositionType { get; }

    /// <summary>Gets the required raw content-pack SHA-256 digest.</summary>
    string ExpectedRawPackSha256 { get; }

    /// <summary>Gets the digest of the immutable typed pack validated by this provider, when available.</summary>
    string? ValidatedRawPackSha256 { get; }

    /// <summary>Rejects persisted facts that conflict with declarations in the exact pinned pack.</summary>
    void ValidatePersistedComposition(ICharacterComposition composition);
}

namespace Starlights.Modules.Characters.Domain.Building.Migration;

/// <summary>
/// Validates the Ruleset-owned, versioned owner-facing preview detail for one exact migration pair.
/// Implementations must reject unknown or duplicate fields, unsupported versions and composition data.
/// Validation must be deterministic and must not read mutable external state or produce side effects.
/// </summary>
public interface ICharacterMigrationPreviewDetailValidator
{
    /// <summary>
    /// Gets the exact migration policy whose detail schema is supported.
    /// </summary>
    CharacterMigrationPair Pair { get; }

    /// <summary>
    /// Determines whether the detail matches an explicitly supported schema.
    /// </summary>
    bool IsAllowed(CharacterMigrationPreviewInfo preview);
}

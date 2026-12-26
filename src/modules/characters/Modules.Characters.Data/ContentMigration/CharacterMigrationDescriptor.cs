using Starlights.Modules.Characters.Domain.Building.Migration;

namespace Starlights.Modules.Characters.Data.ContentMigration;

/// <summary>
/// Explicit administrator-owned trust registration, separate from the provider registration.
/// </summary>
public sealed record CharacterMigrationDescriptor(CharacterMigrationPair Pair,
    CharacterMigrationArtifact Source, CharacterMigrationArtifact Target);

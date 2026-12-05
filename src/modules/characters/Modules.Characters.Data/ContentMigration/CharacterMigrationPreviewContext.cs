using Starlights.Modules.Characters.Domain.Building.Migration;

namespace Starlights.Modules.Characters.Data.ContentMigration;

/// <summary>
/// Owner-facing facts from one protected source snapshot and its verified planner invocation.
/// Readiness is ready or blocked; it is derived by the store, not supplied by a client.
/// </summary>
public sealed record CharacterMigrationPreviewContext(CharacterMigrationPair Pair, long SourceRevision,
    string SourceDigest, string TargetDigest, string Readiness, CharacterMigrationPreviewInfo Information);

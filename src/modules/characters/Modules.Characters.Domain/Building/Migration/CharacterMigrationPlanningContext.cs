namespace Starlights.Modules.Characters.Domain.Building.Migration;

/// <summary>
/// Server-computed execution binding for truthful planner provenance. These digests/hash
/// are computed from protected state and verified artifact bytes, not supplied by clients.
/// </summary>
public sealed record CharacterMigrationPlanningContext(CharacterMigrationSource Source,
    Guid OperationId, string SourceStateSha256, string SourceArtifactSha256, string TargetArtifactSha256);

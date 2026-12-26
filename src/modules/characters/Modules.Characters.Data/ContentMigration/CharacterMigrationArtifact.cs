namespace Starlights.Modules.Characters.Data.ContentMigration;

/// <summary>
/// Server-configured trusted digest and loader, independent of planner output and clients.
/// Actual bytes are copied and verified on every planning execution.
/// </summary>
public sealed record CharacterMigrationArtifact(string Sha256,
    Func<CancellationToken, Task<byte[]>> LoadAsync);

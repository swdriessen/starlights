using Starlights.Modules.Characters.Domain.Building.Migration;

namespace Starlights.Modules.Characters.Data.ContentMigration;

/// <summary>
/// Transient read-only preview. A null token is blocking and cannot authorize a write.
/// Decline discards this value; no reservation or cancellation record exists.
/// </summary>
public sealed record CharacterMigrationPreview(string? ApprovalToken,
    IReadOnlyList<CharacterMigrationIssue> Issues);

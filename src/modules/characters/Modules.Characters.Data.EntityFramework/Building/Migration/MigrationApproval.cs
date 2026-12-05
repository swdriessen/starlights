using Starlights.Modules.Characters.Domain.Building.Migration;

namespace Starlights.Modules.Characters.Data.EntityFramework.Building.Migration;

internal sealed record MigrationApproval
{
    public required Guid CharacterId { get; init; }
    public required Guid OwnerId { get; init; }
    public required Guid OperationId { get; init; }
    public required CharacterMigrationPair Pair { get; init; }
    public required long ExpectedRevision { get; init; }
    public required string SourceDigest { get; init; }
    public required string TargetDigest { get; init; }
    public required string SourceHash { get; init; }
    public required string CandidateHash { get; init; }
    public required string IdentityMaterial { get; init; }
    public required string Fingerprint { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
}

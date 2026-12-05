using Starlights.Modules.Characters.Domain.Building.Migration;

namespace Starlights.Modules.Characters.Data.ContentMigration;

/// <summary>
/// Neutral migration boundary. Owner identity must be supplied by authenticated
/// server orchestration, never copied from client input. HTTP antiforgery belongs
/// to that future orchestration; this store exposes no endpoint.
/// </summary>
public interface ICharacterMigrationStore
{
    /// <summary>
    /// Computes a transient preview without persisting any operation state.
    /// </summary>
    Task<CharacterMigrationPreview> PreviewAsync(Guid characterId, Guid ownerId, Guid operationId,
        CharacterMigrationPair pair, CancellationToken cancellationToken);

    /// <summary>
    /// Revalidates protected approval and commits one target build and v3 receipt atomically.
    /// Exact replay permits an expired but integrity-valid token. No caller candidate is accepted.
    /// </summary>
    Task<CharacterMigrationReceipt> ConfirmAsync(Guid characterId, Guid ownerId, Guid operationId,
        string approvalToken, CancellationToken cancellationToken);

    /// <summary>
    /// Retrieves an original outcome independently of tokens, without claiming exact replay.
    /// Current and acceptance owners must both match.
    /// </summary>
    Task<CharacterMigrationReceipt?> FindReceiptAsync(Guid characterId, Guid ownerId, Guid operationId,
        CancellationToken cancellationToken);
}

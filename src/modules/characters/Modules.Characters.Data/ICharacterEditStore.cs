using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;

namespace Starlights.Modules.Characters.Data;

/// <summary>Atomic persistence boundary for revision-checked facts and durable calculation operations.</summary>
public interface ICharacterEditStore
{
    /// <summary>Reads a current owner-scoped aggregate and outcome.</summary>
    Task<CharacterEditState?> ReadAsync(Guid characterId, Guid ownerId, CancellationToken cancellationToken);
    /// <summary>Looks up any reserved operation only within its owner's Character.</summary>
    Task<CharacterOperationResult?> FindOperationAsync(Guid characterId, Guid ownerId, Guid operationId, CancellationToken cancellationToken);
    /// <summary>Atomically commits accepted facts and a version-2 receipt, or rejects a raced key/revision.</summary>
    Task<bool> AcceptAsync(
        Character character,
        CharacterEditOperationRequest operation,
        CancellationToken cancellationToken,
        string? capabilityPayload = null);
    /// <summary>Reserves the unique operation key, generates an opaque result, and commits one complete preview.</summary>
    Task<CharacterOperationResult> PreparePreviewAsync(
        Guid characterId,
        Guid ownerId,
        CharacterEditOperationRequest operation,
        Func<CancellationToken, Task<string>> generatePayload,
        CancellationToken cancellationToken);
    /// <summary>Conditionally accepts a saved preview and Character revision in one transaction.</summary>
    Task<CharacterOperationResult> ConfirmPreviewAsync(
        Character character,
        Guid ownerId,
        CharacterEditOperationRequest operation,
        Func<Character, string, EditAcceptanceCandidate, CancellationToken, Task<Character>> applyPreparedOperation,
        CancellationToken cancellationToken);
    /// <summary>Conditionally cancels a saved preview without changing the Character.</summary>
    Task<CharacterOperationResult> CancelPreviewAsync(
        Guid characterId,
        Guid ownerId,
        CharacterEditOperationRequest operation,
        CancellationToken cancellationToken);
    /// <summary>Persists a result or explicit failure, publishing a cache only for its exact revision.</summary>
    Task CompleteAsync(Guid characterId, long revision, Guid operationId, string? sheet, string? failure, CancellationToken cancellationToken);
    /// <summary>Explicitly fails pending operations interrupted by an application restart.</summary>
    Task FailInterruptedAsync(CancellationToken cancellationToken);
}

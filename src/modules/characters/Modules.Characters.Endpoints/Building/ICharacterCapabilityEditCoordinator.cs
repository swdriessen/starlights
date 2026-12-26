using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Executes a server-bound capability command through the owned Character edit protocol.</summary>
public interface ICharacterCapabilityEditCoordinator
{
    /// <summary>Returns the current owned snapshot and the original accepted revision, or null if not owned.</summary>
    Task<CharacterCapabilityEditResult?> EditAsync<TCommand>(
        Guid characterId, ICharacterCapabilityEditRequest request, TCommand command,
        CancellationToken cancellationToken);

    /// <summary>Executes a capability edit using its stable logical operation kind and fingerprint intent.</summary>
    Task<CharacterCapabilityEditResult?> EditLogicalOperationAsync<TCommand>(
        Guid characterId,
        ICharacterCapabilityEditRequest request,
        string operationKind,
        object fingerprintIntent,
        TCommand command,
        CancellationToken cancellationToken);

    /// <summary>Finds an operation only when the authenticated caller owns its Character.</summary>
    Task<CharacterOperationResult?> FindOperationAsync(
        Guid characterId, Guid operationId, CancellationToken cancellationToken);

    /// <summary>Persists one capability-owned opaque preview through the shared Character operation namespace.</summary>
    Task<CharacterCapabilityOperationResult?> PreparePreviewAsync(
        Guid characterId,
        CharacterEditOperationRequest operation,
        Func<CharacterEditState, CancellationToken, Task<string>> generatePayload,
        CancellationToken cancellationToken);

    /// <summary>Accepts a saved preview once and completes the ordinary durable Character processing lifecycle.</summary>
    Task<CharacterCapabilityOperationResult?> ConfirmPreviewAsync(
        Guid characterId,
        CharacterEditOperationRequest operation,
        Func<Character, string, EditAcceptanceCandidate, CancellationToken, Task<Character>> applyPreparedOperation,
        CancellationToken cancellationToken);

    /// <summary>Conditionally cancels one owner-scoped preview without changing Character facts.</summary>
    Task<CharacterCapabilityOperationResult?> CancelPreviewAsync(
        Guid characterId,
        CharacterEditOperationRequest operation,
        CancellationToken cancellationToken);
}

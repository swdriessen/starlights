using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.Modules.Characters.Data;

/// <summary>Version-2 identity and exact binding for one logical Character edit operation.</summary>
/// <param name="OperationId">The operation key reserved within the Character.</param>
/// <param name="OperationKind">The stable logical operation kind shared by its lifecycle commands.</param>
/// <param name="ExpectedContent">The exact pinned content binding required by the edit.</param>
/// <param name="ExpectedRevision">The Character revision against which the operation was prepared.</param>
/// <param name="Fingerprint">The version-2 canonical logical-request fingerprint.</param>
public sealed record CharacterEditOperationRequest(
    Guid OperationId,
    string OperationKind,
    CharacterContentBinding ExpectedContent,
    long ExpectedRevision,
    string Fingerprint);

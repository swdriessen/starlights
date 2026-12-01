namespace Starlights.Modules.Characters.Data;

/// <summary>A durable acceptance receipt used to disambiguate a dropped HTTP response.</summary>
/// <param name="OperationId">The operation key reserved within the Character.</param>
/// <param name="AcceptedRevision">The original Character revision accepted by this operation.</param>
/// <param name="Fingerprint">The versioned request fingerprint retained for idempotent replay.</param>
/// <param name="Status">The existing post-accept processing state.</param>
/// <param name="FingerprintVersion">The fingerprint algorithm version used by the receipt.</param>
/// <param name="OperationKind">The known logical operation kind, or null for a legacy receipt.</param>
public sealed record CharacterAcceptedOperation(
    Guid OperationId,
    long AcceptedRevision,
    string Fingerprint,
    string Status,
    int FingerprintVersion = 1,
    string? OperationKind = null);

namespace Starlights.Modules.Characters.Data.ContentMigration;

/// <summary>
/// Immutable v3 accepted outcome. Processing status/sheet are deliberately separate
/// from this original outcome and any independently read current Character snapshot.
/// </summary>
public sealed record CharacterMigrationReceipt : CharacterOperationResult
{
    /// <summary>
    /// Creates the original owner-bound outcome.
    /// </summary>
    public CharacterMigrationReceipt(Guid operationId, string fingerprint, Guid ownerId,
        long expectedRevision, long acceptedRevision, string outcomePayload, string outcomeDigest)
        : base(operationId, fingerprint, 3)
    {
        OwnerIdAtAcceptance = ownerId;
        ExpectedRevision = expectedRevision;
        AcceptedRevision = acceptedRevision;
        OutcomePayload = outcomePayload;
        OutcomeDigest = outcomeDigest;
    }

    /// <summary>
    /// Gets immutable acceptance ownership, additionally checked against the current owner.
    /// </summary>
    public Guid OwnerIdAtAcceptance { get; }

    /// <summary>
    /// Gets the original source revision.
    /// </summary>
    public long ExpectedRevision { get; }

    /// <summary>
    /// Gets the original committed target revision.
    /// </summary>
    public long AcceptedRevision { get; }

    /// <summary>
    /// Gets the immutable versioned server-generated outcome.
    /// </summary>
    public string OutcomePayload { get; }

    /// <summary>
    /// Gets its verified SHA-256 digest.
    /// </summary>
    public string OutcomeDigest { get; }
}

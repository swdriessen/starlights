namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>An immutable operation row selected by Character persistence for evidence validation.</summary>
public sealed record CharacterOperationEvidence
{
    internal CharacterOperationEvidence(Guid operationId, int fingerprintVersion, string fingerprint,
        string operationKind, string origin, string lifecycle, long expectedRevision, long? acceptedRevision,
        bool retainedAsEvidence, string payload, string payloadDigest)
    {
        OperationId = operationId;
        FingerprintVersion = fingerprintVersion;
        Fingerprint = fingerprint;
        OperationKind = operationKind;
        Origin = origin;
        Lifecycle = lifecycle;
        ExpectedRevision = expectedRevision;
        AcceptedRevision = acceptedRevision;
        RetainedAsEvidence = retainedAsEvidence;
        Payload = payload;
        PayloadDigest = payloadDigest;
    }

    /// <summary>Gets the operation identity.</summary>
    public Guid OperationId { get; }

    /// <summary>Gets the fingerprint version.</summary>
    public int FingerprintVersion { get; }

    /// <summary>Gets the stored fingerprint.</summary>
    public string Fingerprint { get; }

    /// <summary>Gets the operation kind.</summary>
    public string OperationKind { get; }

    /// <summary>Gets the operation origin.</summary>
    public string Origin { get; }

    /// <summary>Gets the operation lifecycle state.</summary>
    public string Lifecycle { get; }

    /// <summary>Gets the revision from which the operation was prepared.</summary>
    public long ExpectedRevision { get; }

    /// <summary>Gets the accepted revision, if any.</summary>
    public long? AcceptedRevision { get; }

    /// <summary>Gets whether the accepted operation is retained as evidence.</summary>
    public bool RetainedAsEvidence { get; }

    /// <summary>Gets the opaque payload.</summary>
    public string Payload { get; }

    /// <summary>Gets the checked digest of the opaque payload.</summary>
    public string PayloadDigest { get; }
}

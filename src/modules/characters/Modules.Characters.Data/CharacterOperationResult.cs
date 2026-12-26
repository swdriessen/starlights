using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.Modules.Characters.Data;

/// <summary>A neutral discriminated result for an operation reserved in the shared Character namespace.</summary>
public abstract record CharacterOperationResult
{
    private protected CharacterOperationResult(Guid operationId, string fingerprint, int fingerprintVersion)
    {
        OperationId = operationId;
        Fingerprint = fingerprint;
        FingerprintVersion = fingerprintVersion;
    }

    /// <summary>Gets the operation key reserved within the Character.</summary>
    public Guid OperationId { get; }

    /// <summary>Gets the request fingerprint retained by the operation.</summary>
    public string Fingerprint { get; }

    /// <summary>Gets the fingerprint algorithm version retained by the operation.</summary>
    public int FingerprintVersion { get; }
}

/// <summary>A preserved version-1 receipt whose original logical operation kind is unknown.</summary>
public sealed record CharacterLegacyOperationReceipt : CharacterOperationResult
{
    /// <summary>Creates a legacy accepted receipt without inferring its original operation kind.</summary>
    public CharacterLegacyOperationReceipt(Guid operationId, string fingerprint, long acceptedRevision, string status)
        : base(operationId, fingerprint, 1)
    {
        AcceptedRevision = acceptedRevision;
        Status = status;
    }

    /// <summary>Gets the original accepted Character revision.</summary>
    public long AcceptedRevision { get; }

    /// <summary>Gets the original post-accept processing status.</summary>
    public string Status { get; }
}

/// <summary>A version-2 operation whose Character edit has been accepted.</summary>
public sealed record CharacterAcceptedOperationReceipt : CharacterOperationResult
{
    /// <summary>Creates a version-2 accepted receipt.</summary>
    public CharacterAcceptedOperationReceipt(
        Guid operationId,
        string fingerprint,
        string operationKind,
        long expectedRevision,
        long acceptedRevision,
        string status,
        string? capabilityPayload,
        string? capabilityPayloadDigest)
        : base(operationId, fingerprint, 2)
    {
        OperationKind = operationKind;
        ExpectedRevision = expectedRevision;
        AcceptedRevision = acceptedRevision;
        Status = status;
        CapabilityPayload = capabilityPayload;
        CapabilityPayloadDigest = capabilityPayloadDigest;
    }

    /// <summary>Gets the stable logical kind of this operation.</summary>
    public string OperationKind { get; }

    /// <summary>Gets the expected revision bound by the operation.</summary>
    public long ExpectedRevision { get; }

    /// <summary>Gets the original accepted Character revision.</summary>
    public long AcceptedRevision { get; }

    /// <summary>Gets the post-accept processing status.</summary>
    public string Status { get; }

    /// <summary>Gets the optional opaque Ruleset-owned payload.</summary>
    public string? CapabilityPayload { get; }

    /// <summary>Gets the digest paired with the opaque payload.</summary>
    public string? CapabilityPayloadDigest { get; }
}

/// <summary>A version-2 operation that has not been accepted as a Character edit.</summary>
public sealed record CharacterPreviewOperation : CharacterOperationResult
{
    /// <summary>Creates a preview or terminal unaccepted operation result.</summary>
    public CharacterPreviewOperation(
        Guid operationId,
        string fingerprint,
        string operationKind,
        long expectedRevision,
        string lifecycleState,
        string capabilityPayload,
        string capabilityPayloadDigest)
        : base(operationId, fingerprint, 2)
    {
        OperationKind = operationKind;
        ExpectedRevision = expectedRevision;
        LifecycleState = lifecycleState;
        CapabilityPayload = capabilityPayload;
        CapabilityPayloadDigest = capabilityPayloadDigest;
    }

    /// <summary>Gets the stable logical kind of this operation.</summary>
    public string OperationKind { get; }

    /// <summary>Gets the expected Character revision.</summary>
    public long ExpectedRevision { get; }

    /// <summary>Gets the current preview lifecycle state.</summary>
    public string LifecycleState { get; }

    /// <summary>Gets the opaque Ruleset-owned preview payload.</summary>
    public string CapabilityPayload { get; }

    /// <summary>Gets the digest paired with the opaque payload.</summary>
    public string CapabilityPayloadDigest { get; }
}

using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Characters;

namespace Starlights.Modules.Characters.Data.EntityFramework.Building;

internal sealed class CharacterEditOperationRecord
{
    public CharacterId CharacterId { get; set; }
    public Guid OperationId { get; set; }
    public long? Revision { get; set; }
    public string Fingerprint { get; set; } = "";
    public int FingerprintVersion { get; set; } = 1;
    public string OperationOrigin { get; set; } = CharacterEditOperationOrigins.Unknown;
    public string? OperationKind { get; set; }
    public long? ExpectedRevision { get; set; }
    public string LifecycleState { get; set; } = CharacterEditOperationLifecycle.Accepted;
    public string? Status { get; set; } = CharacterEditOperationStatuses.Pending;
    public string? CapabilityPayload { get; set; }
    public string? CapabilityPayloadDigest { get; set; }
    public bool RetainedAsEvidence { get; set; }
    public string? Failure { get; set; }
    public string? Sheet { get; set; }
    public Guid? OwnerIdAtAcceptance { get; set; }

    public void ValidateLifecycle()
    {
        var accepted = LifecycleState == CharacterEditOperationLifecycle.Accepted;
        var preview = LifecycleState is CharacterEditOperationLifecycle.PreviewReady
            or CharacterEditOperationLifecycle.PreviewStale
            or CharacterEditOperationLifecycle.PreviewCancelled;

        if (!accepted && !preview
            || RetainedAsEvidence && (!accepted || FingerprintVersion != 2
                || OperationOrigin != CharacterEditOperationOrigins.Preview
                || string.IsNullOrWhiteSpace(CapabilityPayload)))
        {
            throw InvalidLifecycle();
        }

        if (accepted)
        {
            if (Revision is null || Status is not (
                CharacterEditOperationStatuses.Pending
                or CharacterEditOperationStatuses.Ready
                or CharacterEditOperationStatuses.Failed))
            {
                throw InvalidLifecycle();
            }

            if (FingerprintVersion == 3)
            {
                if (OperationOrigin != CharacterEditOperationOrigins.Preview
                    || OperationKind != "character-content-migration:us04-v1"
                    || OwnerIdAtAcceptance is null || OwnerIdAtAcceptance == Guid.Empty
                    || ExpectedRevision is null || ExpectedRevision < 0 || ExpectedRevision == long.MaxValue
                    || Revision != ExpectedRevision + 1
                    || Fingerprint.Length != 64 || !Fingerprint.All(Uri.IsHexDigit)
                    || string.IsNullOrWhiteSpace(CapabilityPayload)
                    || CapabilityPayloadDigest != CharacterOperationPayload.Digest(CapabilityPayload))
                {
                    throw InvalidLifecycle();
                }
                return;
            }
            if (OwnerIdAtAcceptance is not null)
            {
                throw InvalidLifecycle();
            }

            if (FingerprintVersion == 1)
            {
                if (OperationOrigin != CharacterEditOperationOrigins.Unknown
                    || OperationKind is not null || ExpectedRevision is not null
                    || CapabilityPayload is not null || CapabilityPayloadDigest is not null)
                {
                    throw InvalidLifecycle();
                }

                return;
            }

            if (FingerprintVersion != 2
                || OwnerIdAtAcceptance is not null
                || OperationOrigin is not (
                    CharacterEditOperationOrigins.Unknown
                    or CharacterEditOperationOrigins.Direct
                    or CharacterEditOperationOrigins.Preview)
                || string.IsNullOrWhiteSpace(OperationKind)
                || ExpectedRevision is null || ExpectedRevision < 0 || ExpectedRevision == long.MaxValue
                || Revision != ExpectedRevision + 1
                || (CapabilityPayload is null) != (CapabilityPayloadDigest is null)
                || (CapabilityPayload is not null
                    && CapabilityPayloadDigest != CharacterOperationPayload.Digest(CapabilityPayload)))
            {
                throw InvalidLifecycle();
            }

            return;
        }

        if (FingerprintVersion != 2
            || OperationOrigin is not (CharacterEditOperationOrigins.Unknown or CharacterEditOperationOrigins.Preview)
            || string.IsNullOrWhiteSpace(OperationKind)
            || ExpectedRevision is null || ExpectedRevision < 0 || ExpectedRevision == long.MaxValue
            || Revision is not null || Status is not null
            || Failure is not null || Sheet is not null
            || string.IsNullOrWhiteSpace(CapabilityPayload)
            || string.IsNullOrWhiteSpace(CapabilityPayloadDigest)
            || CapabilityPayloadDigest != CharacterOperationPayload.Digest(CapabilityPayload))
        {
            throw InvalidLifecycle();
        }
    }

    public void ValidateNewOrigin(string requiredOrigin)
    {
        if (requiredOrigin is not (CharacterEditOperationOrigins.Direct or CharacterEditOperationOrigins.Preview)
            || OperationOrigin != requiredOrigin
            || (requiredOrigin == CharacterEditOperationOrigins.Direct
                && LifecycleState != CharacterEditOperationLifecycle.Accepted)
            || (requiredOrigin == CharacterEditOperationOrigins.Preview
                && LifecycleState != CharacterEditOperationLifecycle.PreviewReady))
        {
            throw InvalidLifecycle();
        }

        ValidateLifecycle();
    }

    private static InvalidCharacterStateException InvalidLifecycle()
    {
        return new("Saved Character operation lifecycle metadata is invalid.");
    }
}

internal static class CharacterEditOperationOrigins
{
    public const string Unknown = "unknown";
    public const string Direct = "direct";
    public const string Preview = "preview";
}

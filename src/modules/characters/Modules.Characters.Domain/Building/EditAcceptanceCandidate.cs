namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>
/// Identifies a proposed Character edit before its atomic acceptance.
/// </summary>
public sealed record EditAcceptanceCandidate
{
    private EditAcceptanceCandidate(Guid operationId, long expectedRevision)
    {
        OperationId = operationId;
        ExpectedRevision = expectedRevision;
        AcceptedRevision = checked(expectedRevision + 1);
    }

    /// <summary>
    /// Gets the identity retained for retries of the logical edit.
    /// </summary>
    public Guid OperationId { get; }

    /// <summary>
    /// Gets the revision against which the edit is proposed.
    /// </summary>
    public long ExpectedRevision { get; }

    /// <summary>
    /// Gets the proposed revision, which is not authoritative until commit.
    /// </summary>
    public long AcceptedRevision { get; }

    /// <summary>
    /// Creates a candidate with a valid operation identity and revision.
    /// </summary>
    public static EditAcceptanceCandidate Create(Guid operationId, long expectedRevision)
    {
        if (operationId == Guid.Empty)
        {
            throw new ArgumentException("An operation identity is required.", nameof(operationId));
        }

        if (expectedRevision < 0 || expectedRevision == long.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(expectedRevision));
        }

        return new EditAcceptanceCandidate(operationId, expectedRevision);
    }
}

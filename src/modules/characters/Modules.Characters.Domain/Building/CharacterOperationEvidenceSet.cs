using System.Collections.ObjectModel;

namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>
/// A copied, owner-scoped evidence snapshot supplied by Character persistence.
/// Construction alone is not authorization or proof of a committed operation.
/// </summary>
public sealed class CharacterOperationEvidenceSet
{
    internal CharacterOperationEvidenceSet(CharacterOperationEvidencePhase phase,
        IEnumerable<CharacterOperationEvidence> operations)
    {
        Phase = phase;
        Operations = new ReadOnlyDictionary<Guid, CharacterOperationEvidence>(
            operations.ToDictionary(operation => operation.OperationId));
    }

    /// <summary>Gets the validation phase.</summary>
    public CharacterOperationEvidencePhase Phase { get; }

    /// <summary>Gets the immutable operation snapshot indexed by operation identity.</summary>
    public IReadOnlyDictionary<Guid, CharacterOperationEvidence> Operations { get; }
}

using System.Text.Json;

namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>Validates receipt-backed composition against owner-scoped operation evidence.</summary>
public interface IOperationEvidenceCompositionValidator : IContextualPersistedCompositionContentValidator
{
    /// <summary>Gets the distinct operation identities required by all retained facts.</summary>
    IReadOnlyList<Guid> RequiredOperationIds(ICharacterComposition composition);

    /// <summary>Validates evidence and returns the original fingerprint intents.</summary>
    IReadOnlyList<CharacterOperationFingerprintClaim> ValidateOperationEvidence(
        ICharacterComposition composition, CharacterCompositionValidationContext context,
        CharacterOperationEvidenceSet evidence);

    /// <summary>Validates the transition between authoritative and tentative compositions.</summary>
    void ValidateOperationTransition(ICharacterComposition before, ICharacterComposition candidate,
        CharacterCompositionValidationContext context, CharacterOperationEvidenceSet evidence);

    /// <summary>
    /// Validates a transaction's actual operation and optionally claims the canonical intent
    /// that persistence must compare with that operation's fingerprint.
    /// </summary>
    JsonElement? ValidateTransactionOperation(ICharacterComposition before, ICharacterComposition candidate,
        CharacterCompositionValidationContext context, CharacterOperationEvidencePhase phase, string operationKind);
}

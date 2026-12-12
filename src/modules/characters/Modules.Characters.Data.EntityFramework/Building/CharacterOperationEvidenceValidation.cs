using Microsoft.EntityFrameworkCore;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;

namespace Starlights.Modules.Characters.Data.EntityFramework.Building;

/// <summary>Dispatches owner-scoped receipt evidence without exposing persistence to a Ruleset.</summary>
internal static class CharacterOperationEvidenceValidation
{
    internal static IOperationEvidenceCompositionValidator? Resolve(
        ICharacterRuleset ruleset, CharacterContentBinding content,
        IPersistedCompositionContentValidatorResolver resolver)
    {
        var key = (ruleset as IRequiredOperationEvidenceValidation)
            ?.RequiredOperationEvidenceValidatorFor(content);
        if (key is null)
        {
            var contextualKey = (ruleset as IRequiredContextualCompositionContentValidation)
                ?.RequiredContextualValidatorFor(content);
            if (contextualKey is not null
                && resolver.ResolveRequired(contextualKey, ruleset.CompositionType) is IOperationEvidenceCompositionValidator)
            {
                throw new CompositionContentValidatorConfigurationException(
                    "The contextual evidence validator has no required evidence policy.");
            }
            return null;
        }
        if (ruleset is not IRequiredCompositionContentValidation policy
            || policy.RequiredValidatorFor(content) != key
            || policy.RequiredValidatorKeys.Count(item => item == key) != 1
            || policy.RequiredValidatorKeys.Distinct().Count() != policy.RequiredValidatorKeys.Count
            || (ruleset as IRequiredContextualCompositionContentValidation)
                ?.RequiredContextualValidatorFor(content) != key
            || key.RulesetId != ruleset.Id || key.Content != content)
        {
            throw new CompositionContentValidatorConfigurationException("The evidence policy does not match the exact contextual validator.");
        }
        var resolved = resolver.ResolveRequired(key, ruleset.CompositionType);
        if (resolved is not IOperationEvidenceCompositionValidator validator
            || validator.Key != key || validator.CompositionType != ruleset.CompositionType
            || !StringComparer.Ordinal.Equals(validator.ExpectedRawPackSha256, validator.ValidatedRawPackSha256)
            || string.IsNullOrWhiteSpace(validator.ValidatedRawPackSha256))
        {
            throw new CompositionContentValidatorConfigurationException("The exact evidence validator is missing or mismatched.");
        }
        return validator;
    }

    internal static async Task<bool> ValidateAsync(
        CharactersContext db, IOperationEvidenceCompositionValidator validator,
        ICharacterComposition candidate, CharacterCompositionValidationContext validationContext,
        CharacterOperationEvidencePhase phase, ICharacterComposition? before,
        CharacterEditOperationRecord? provisional, CancellationToken cancellationToken)
    {
        var ids = ReadIds(validator, candidate);
        var beforeIds = before is null ? [] : ReadIds(validator, before);
        if (phase != CharacterOperationEvidencePhase.ConfirmCandidate && provisional is not null
            || phase == CharacterOperationEvidencePhase.ConfirmCandidate && provisional is null)
        {
            throw new InvalidOperationException("The receipt evidence phase is inconsistent.");
        }

        var records = new List<CharacterEditOperationRecord>();
        var requested = ids.Where(id => provisional is null || id != provisional.OperationId).ToArray();
        foreach (var chunk in requested.Chunk(500))
        {
            var rows = await (from operation in db.Set<CharacterEditOperationRecord>().AsNoTracking()
                              join character in db.Set<Character>().AsNoTracking()
                                  on operation.CharacterId equals character.Id
                              where operation.CharacterId == new CharacterId(validationContext.CharacterId)
                                  && character.OwnerId == validationContext.OwnerId
                                  && chunk.Contains(operation.OperationId)
                              select operation).ToListAsync(cancellationToken);
            records.AddRange(rows);
        }
        if (provisional is not null && ids.Contains(provisional.OperationId))
        {
            if (provisional.CharacterId.Value != validationContext.CharacterId
                || validationContext.Acceptance?.OperationId != provisional.OperationId
                || validationContext.Acceptance.ExpectedRevision != provisional.ExpectedRevision)
            {
                throw new InvalidCharacterStateException("The provisional evidence does not belong to this confirmation.");
            }
            records.Add(provisional);
        }
        if (records.Count != ids.Length || records.Select(row => row.OperationId).Distinct().Count() != ids.Length)
        {
            throw new InvalidCharacterStateException("The Character's required operation evidence is missing.");
        }

        var evidenceValues = new List<CharacterOperationEvidence>(records.Count);
        foreach (var row in records)
        {
            row.ValidateLifecycle();
            var isProvisional = ReferenceEquals(row, provisional);
            if (row.FingerprintVersion != 2 || row.OperationOrigin != CharacterEditOperationOrigins.Preview
                || string.IsNullOrWhiteSpace(row.OperationKind) || row.ExpectedRevision is null
                || string.IsNullOrWhiteSpace(row.CapabilityPayload) || string.IsNullOrWhiteSpace(row.CapabilityPayloadDigest)
                || isProvisional && (row.LifecycleState != CharacterEditOperationLifecycle.PreviewReady
                    || row.RetainedAsEvidence)
                || !isProvisional && (row.LifecycleState != CharacterEditOperationLifecycle.Accepted
                    || !row.RetainedAsEvidence || row.Revision > validationContext.Revision))
            {
                throw new InvalidCharacterStateException("The Character's operation evidence is invalid.");
            }
            evidenceValues.Add(new(row.OperationId, row.FingerprintVersion, row.Fingerprint,
                row.OperationKind, row.OperationOrigin, row.LifecycleState, row.ExpectedRevision.Value,
                row.Revision, row.RetainedAsEvidence, row.CapabilityPayload, row.CapabilityPayloadDigest));
        }
        var evidence = new CharacterOperationEvidenceSet(phase, evidenceValues);
        var claims = validator.ValidateOperationEvidence(candidate, validationContext, evidence);
        if (claims is null || claims.Count != ids.Length
            || claims.Any(claim => claim is null || !evidence.Operations.ContainsKey(claim.OperationId))
            || claims.Select(claim => claim.OperationId).Distinct().Count() != ids.Length)
        {
            throw new InvalidCharacterStateException("The Ruleset did not account for the exact operation evidence.");
        }
        foreach (var claim in claims)
        {
            var row = evidence.Operations[claim.OperationId];
            var expected = CharacterOperationFingerprint.Create(validationContext.CharacterId, row.OperationKind,
                validationContext.Content, row.ExpectedRevision, claim.Intent);
            if (!StringComparer.Ordinal.Equals(expected, row.Fingerprint))
            {
                throw new InvalidCharacterStateException("The Character's operation fingerprint does not match its evidence.");
            }
        }
        if (before is not null)
        {
            validator.ValidateOperationTransition(before, candidate, validationContext, evidence);
        }
        var introduced = ids.Except(beforeIds).ToArray();
        if (phase == CharacterOperationEvidencePhase.DirectCandidate && introduced.Length != 0
            || phase == CharacterOperationEvidencePhase.ConfirmCandidate
                && introduced.Any(id => id != provisional!.OperationId))
        {
            throw new InvalidCharacterStateException("The edit introduced unauthorized operation evidence.");
        }
        return provisional is not null && introduced.Contains(provisional.OperationId);
    }

    private static Guid[] ReadIds(IOperationEvidenceCompositionValidator validator, ICharacterComposition composition)
    {
        var ids = validator.RequiredOperationIds(composition);
        if (ids is null || ids.Any(id => id == Guid.Empty) || ids.Distinct().Count() != ids.Count)
        {
            throw new InvalidCharacterStateException("The Ruleset returned invalid required operation identities.");
        }
        return ids.ToArray();
    }
}

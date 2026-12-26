using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Data.EntityFramework.Building.Migration;

namespace Starlights.Modules.Characters.Data.EntityFramework.Building;

internal sealed class CharacterEditStore(IDbContextFactory<CharactersContext> factory, CharacterRulesets rulesets,
    IPersistedCompositionContentValidatorResolver contentValidatorResolver,
    ILogger<CharacterEditStore> logger) : ICharacterEditStore
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true
    };

    public async Task<CharacterEditState?> ReadAsync(Guid characterId, Guid ownerId, CancellationToken cancellationToken)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Persistence.Read");
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var restored = await CharacterReconstitution.ReadStableAsync(context, characterId, ownerId,
            rulesets, contentValidatorResolver, legacyIsMissing: false, cancellationToken);
        if (restored is null)
        {
            return null;
        }
        var state = restored.Value.State;
        return new(restored.Value.Character, state.ReadRevision(), state.ReadStatus(), state.ReadOperationId(),
            state.ReadFailure(), state.ReadSheet(), state.ReadSheetRevision());
    }

    public async Task<CharacterOperationResult?> FindOperationAsync(Guid characterId, Guid ownerId, Guid operationId, CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var id = new CharacterId(characterId);
        var operation = await (from record in context.Set<CharacterEditOperationRecord>()
                               join character in context.Set<Character>() on record.CharacterId equals character.Id
                               where record.CharacterId == id && record.OperationId == operationId && character.OwnerId == ownerId
                               select record)
            .SingleOrDefaultAsync(cancellationToken);
        if (operation is null)
        {
            return null;
        }

        operation.ValidateLifecycle();
        ValidatePayloadDigest(operation);
        if (operation.FingerprintVersion == 3 && operation.OwnerIdAtAcceptance != ownerId)
        {
            return null;
        }
        if (operation.FingerprintVersion == 1)
        {
            return new CharacterLegacyOperationReceipt(
                operation.OperationId,
                operation.Fingerprint,
                operation.Revision!.Value,
                operation.Status!);
        }

        return ToResult(operation);
    }

    public async Task<bool> AcceptAsync(
        Character character,
        CharacterEditOperationRequest operation,
        CancellationToken cancellationToken,
        string? capabilityPayload = null)
    {
        ValidateOperation(operation);
        ArgumentNullException.ThrowIfNull(character);
        var acceptance = EditAcceptanceCandidate.Create(operation.OperationId, operation.ExpectedRevision);
        if (!character.IsPreparedFor(acceptance))
        {
            throw new InvalidOperationException("The Character was not prepared for this operation.");
        }

        if (capabilityPayload is not null && string.IsNullOrWhiteSpace(capabilityPayload))
        {
            throw new ArgumentException("An opaque capability payload cannot be empty.", nameof(capabilityPayload));
        }

        using var activity = CharactersInstrumentation.StartActivity("Character.Persistence.AcceptEdit");
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancellationToken);
        if (character.Build?.Content != operation.ExpectedContent)
        {
            return false;
        }

        var build = character.Build!;
        var ruleset = rulesets.GetRequired(build.RulesetId);
        var evidenceValidator = CharacterOperationEvidenceValidation.Resolve(ruleset, build.Content, contentValidatorResolver);
        ICharacterComposition? authoritativeComposition = null;
        if (ruleset is IRequiredContextualCompositionContentValidation contextualPolicy
            && contextualPolicy.RequiredContextualValidatorFor(build.Content) is not null)
        {
            var snapshot = await CharacterReconstitution.ReadOwnedAsync(
                context, character.Id.Value, character.OwnerId, cancellationToken);
            if (snapshot is null || snapshot.ReadRevision() != operation.ExpectedRevision)
            {
                return false;
            }
            var current = await CharacterReconstitution.ReconstituteAsync(context, snapshot, character.Id, character.OwnerId,
                ruleset, contentValidatorResolver, cancellationToken);
            if (current.Build?.Content != operation.ExpectedContent)
            {
                return false;
            }
            authoritativeComposition = current.Build.Composition;
        }
        rulesets.GetRequired(build.RulesetId).Validate(build.Composition);
        ValidateFinalCandidate(character, acceptance);
        if (evidenceValidator is not null)
        {
            var validationContext = CharacterCompositionValidationContext.Tentative(character.Id.Value,
                character.OwnerId, build.RulesetId, build.Content, evidenceValidator.ValidatedRawPackSha256!,
                acceptance, migrationCandidate: false);
            await CharacterOperationEvidenceValidation.ValidateAsync(context, evidenceValidator, build.Composition,
                validationContext, CharacterOperationEvidencePhase.DirectCandidate,
                authoritativeComposition ?? throw new InvalidOperationException("The authoritative composition is missing."),
                null, cancellationToken);
            var claim = evidenceValidator.ValidateTransactionOperation(authoritativeComposition, build.Composition,
                validationContext, CharacterOperationEvidencePhase.DirectCandidate, operation.OperationKind);
            if (claim is { } intent
                && !StringComparer.Ordinal.Equals(operation.Fingerprint,
                    CharacterOperationFingerprint.Create(character.Id.Value, operation.OperationKind,
                        operation.ExpectedContent, operation.ExpectedRevision, intent)))
            {
                throw new InvalidCharacterStateException("The candidate does not match the operation fingerprint.");
            }
        }
        var navigation = character.Navigation
            ?? throw new InvalidOperationException("Accepted Character edits require initialized navigation.");
        var nextRevision = acceptance.AcceptedRevision;
        var composition = JsonSerializer.Serialize(build.Composition, build.Composition.GetType());
        var navigationJson = JsonSerializer.Serialize(navigation, _jsonOptions);
        var updated = await context.Set<CharacterBuildRecord>()
            .Where(record => record.CharacterId == character.Id
                && record.Revision == operation.ExpectedRevision
                && record.Character.OwnerId == character.OwnerId
                && record.PackId == operation.ExpectedContent.PackId
                && record.PackVersion == operation.ExpectedContent.PackVersion
                && record.CharacterElementId == operation.ExpectedContent.CharacterElementId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(record => record.Composition, composition)
                .SetProperty(record => record.NavigationJson, navigationJson)
                .SetProperty(record => record.Revision, nextRevision)
                .SetProperty(record => record.Status, CharacterEditOperationStatuses.Pending)
                .SetProperty(record => record.OperationId, operation.OperationId)
                .SetProperty(record => record.Failure, (string?)null)
                .SetProperty(record => record.Sheet, (string?)null)
                .SetProperty(record => record.SheetRevision, (long?)null),
                cancellationToken);
        if (updated == 0)
        {
            return false;
        }

        var root = await context.Set<Character>().SingleAsync(
            item => item.Id == character.Id && item.OwnerId == character.OwnerId, cancellationToken);
        context.Entry(root).Property(item => item.Name).CurrentValue = character.Name;
        var newReceipt = new CharacterEditOperationRecord
        {
            CharacterId = character.Id,
            OperationId = operation.OperationId,
            Revision = nextRevision,
            Fingerprint = operation.Fingerprint,
            FingerprintVersion = 2,
            OperationOrigin = CharacterEditOperationOrigins.Direct,
            OperationKind = operation.OperationKind,
            ExpectedRevision = operation.ExpectedRevision,
            LifecycleState = CharacterEditOperationLifecycle.Accepted,
            Status = CharacterEditOperationStatuses.Pending,
            CapabilityPayload = capabilityPayload,
            CapabilityPayloadDigest = capabilityPayload is null
                ? null
                : CharacterOperationPayload.Digest(capabilityPayload)
        };
        newReceipt.ValidateNewOrigin(CharacterEditOperationOrigins.Direct);
        context.Add(newReceipt);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return false;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            await using var check = await factory.CreateDbContextAsync(cancellationToken);
            if (await check.Set<CharacterEditOperationRecord>().AnyAsync(record => record.CharacterId == character.Id
                && (record.OperationId == operation.OperationId
                    || record.Revision == operation.ExpectedRevision + 1), cancellationToken))
            {
                return false;
            }

            throw;
        }
        CharacterRevisionMetrics.Record("direct", nextRevision);
        logger.LogInformation("Accepted Character {CharacterId} revision {Revision} operation {OperationId}",
            character.Id, nextRevision, operation.OperationId);
        return true;
    }

    public async Task<CharacterOperationResult> PreparePreviewAsync(
        Guid characterId,
        Guid ownerId,
        CharacterEditOperationRequest operation,
        Func<CancellationToken, Task<string>> generatePayload,
        CancellationToken cancellationToken)
    {
        ValidateOperation(operation);
        ArgumentNullException.ThrowIfNull(generatePayload);
        if (characterId == Guid.Empty || ownerId == Guid.Empty)
        {
            throw new ArgumentException("A valid Character and owner identity are required.");
        }

        var existing = await FindOperationForPrepareAsync(
            characterId, ownerId, operation.OperationId, cancellationToken);
        if (existing is not null)
        {
            return ResolvePrepareRetry(existing.Value.Result, operation, existing.Value.Origin);
        }

        using var activity = CharactersInstrumentation.StartActivity("Character.Persistence.PrepareOperation");
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancellationToken);

        var build = await context.Set<CharacterBuildRecord>().AsNoTracking()
            .Include(record => record.Character)
            .SingleOrDefaultAsync(record => record.CharacterId == new CharacterId(characterId)
                && record.Character.OwnerId == ownerId, cancellationToken);
        if (build is null || build.Revision != operation.ExpectedRevision
            || !ContentMatches(build, operation.ExpectedContent))
        {
            throw new CharacterOperationConflictException();
        }

        var record = new CharacterEditOperationRecord
        {
            CharacterId = new CharacterId(characterId),
            OperationId = operation.OperationId,
            Revision = null,
            Fingerprint = operation.Fingerprint,
            FingerprintVersion = 2,
            OperationOrigin = CharacterEditOperationOrigins.Preview,
            OperationKind = operation.OperationKind,
            ExpectedRevision = operation.ExpectedRevision,
            LifecycleState = CharacterEditOperationLifecycle.PreviewReady,
            Status = null,
            // This complete placeholder exists only inside the uncommitted transaction.
            CapabilityPayload = "{}",
            CapabilityPayloadDigest = CharacterOperationPayload.Digest("{}")
        };
        record.ValidateNewOrigin(CharacterEditOperationOrigins.Preview);
        context.Add(record);
        try
        {
            // The primary-key insert acquires the database arbitration point before generation.
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            var winner = await FindOperationForPrepareAsync(
                characterId, ownerId, operation.OperationId, cancellationToken);
            if (winner is not null)
            {
                return ResolvePrepareRetry(winner.Value.Result, operation, winner.Value.Origin);
            }

            throw;
        }

        string payload;
        try
        {
            payload = await generatePayload(cancellationToken);
            if (string.IsNullOrWhiteSpace(payload))
            {
                throw new InvalidOperationException("The capability preview payload cannot be empty.");
            }

            record.CapabilityPayload = payload;
            record.CapabilityPayloadDigest = CharacterOperationPayload.Digest(payload);
            await context.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }

        try
        {
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            try
            {
                await transaction.DisposeAsync();
                await context.DisposeAsync();
            }
            catch
            {
                // Continue by resolving the original key on a fresh context.
            }

            (CharacterOperationResult Result, string Origin)? outcome;
            try
            {
                outcome = await FindOperationForPrepareAsync(
                    characterId, ownerId, operation.OperationId, CancellationToken.None);
            }
            catch (Exception lookupException)
            {
                throw new CharacterOperationOutcomeUnknownException(
                    new AggregateException(exception, lookupException));
            }
            if (outcome is not null)
            {
                return ResolvePrepareRetry(outcome.Value.Result, operation, outcome.Value.Origin);
            }

            throw new CharacterOperationOutcomeUnknownException(exception);
        }

        record.ValidateLifecycle();
        ValidatePayloadDigest(record);
        logger.LogInformation("Prepared Character operation {OperationId} at expected revision {ExpectedRevision}",
            operation.OperationId, operation.ExpectedRevision);
        return ToResult(record);
    }

    public async Task<CharacterOperationResult> ConfirmPreviewAsync(
        Character character,
        Guid ownerId,
        CharacterEditOperationRequest operation,
        Func<Character, string, EditAcceptanceCandidate, CancellationToken, Task<Character>> applyPreparedOperation,
        CancellationToken cancellationToken)
    {
        ValidateOperation(operation);
        ArgumentNullException.ThrowIfNull(character);
        ArgumentNullException.ThrowIfNull(applyPreparedOperation);
        if (ownerId == Guid.Empty || character.OwnerId != ownerId)
        {
            throw new CharacterOperationConflictException();
        }

        using var activity = CharactersInstrumentation.StartActivity("Character.Persistence.ConfirmOperation");
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancellationToken);
        var record = await FindOwnedRecordAsync(
            context, character.Id.Value, ownerId, operation.OperationId, cancellationToken);
        if (record is null)
        {
            throw new CharacterOperationConflictException();
        }

        record.ValidateLifecycle();
        ValidatePayloadDigest(record);
        ValidateMatches(record, operation);
        if (record.LifecycleState != CharacterEditOperationLifecycle.PreviewReady)
        {
            return ToResult(record);
        }

        var current = await context.Set<CharacterBuildRecord>().AsNoTracking()
            .Include(state => state.Character)
            .SingleOrDefaultAsync(state => state.CharacterId == character.Id
                && state.Character.OwnerId == ownerId, cancellationToken);
        if (current is null)
        {
            throw new CharacterOperationConflictException();
        }

        if (current.Revision != operation.ExpectedRevision
            || !ContentMatches(current, operation.ExpectedContent))
        {
            await TrySetPreviewStateAsync(context, record, CharacterEditOperationLifecycle.PreviewStale,
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return await FindOperationAsync(character.Id.Value, ownerId, operation.OperationId, cancellationToken)
                ?? throw new InvalidCharacterStateException("The operation disappeared after its state transition.");
        }

        var acceptance = EditAcceptanceCandidate.Create(operation.OperationId, operation.ExpectedRevision);
        var acceptedRevision = acceptance.AcceptedRevision;
        var currentRuleset = rulesets.GetRequired(current.Character.RulesetId!);
        var evidenceValidator = CharacterOperationEvidenceValidation.Resolve(
            currentRuleset, operation.ExpectedContent, contentValidatorResolver);
        var applyTo = character;
        ICharacterComposition? authoritativeComposition = null;
        if (currentRuleset is IRequiredContextualCompositionContentValidation contextualPolicy
            && contextualPolicy.RequiredContextualValidatorFor(operation.ExpectedContent) is not null)
        {
            var snapshot = await CharacterReconstitution.ReadOwnedAsync(context, character.Id.Value, ownerId, cancellationToken)
                ?? throw new CharacterOperationConflictException();
            if (snapshot.ReadRevision() != operation.ExpectedRevision)
            {
                throw new CharacterOperationConflictException();
            }
            var authoritative = await CharacterReconstitution.ReconstituteAsync(
                context, snapshot, character.Id, ownerId, currentRuleset, contentValidatorResolver, cancellationToken);
            if (authoritative.Build?.Content != operation.ExpectedContent)
            {
                throw new CharacterOperationConflictException();
            }
            authoritativeComposition = authoritative.Build.Composition;
            if (evidenceValidator is not null)
            {
                applyTo = authoritative;
            }
        }
        var acceptedCharacter = await applyPreparedOperation(
            applyTo, record.CapabilityPayload!, acceptance, cancellationToken);
        ArgumentNullException.ThrowIfNull(acceptedCharacter);
        if (acceptedCharacter.Id != character.Id
            || acceptedCharacter.OwnerId != ownerId
            || acceptedCharacter.Build?.Content != operation.ExpectedContent)
        {
            throw new CharacterOperationConflictException();
        }
        if (!acceptedCharacter.IsPreparedFor(acceptance))
        {
            throw new InvalidOperationException("The Character was not prepared for this operation.");
        }

        var composition = acceptedCharacter.Build!.Composition;
        rulesets.GetRequired(acceptedCharacter.Build.RulesetId).Validate(composition);
        ValidateFinalCandidate(acceptedCharacter, acceptance);
        var retainAsEvidence = false;
        if (evidenceValidator is not null)
        {
            var validationContext = CharacterCompositionValidationContext.Tentative(character.Id.Value, ownerId,
                currentRuleset.Id, operation.ExpectedContent, evidenceValidator.ValidatedRawPackSha256!,
                acceptance, migrationCandidate: false);
            retainAsEvidence = await CharacterOperationEvidenceValidation.ValidateAsync(context, evidenceValidator,
                composition, validationContext, CharacterOperationEvidencePhase.ConfirmCandidate,
                authoritativeComposition ?? throw new InvalidOperationException("The authoritative composition is missing."),
                record, cancellationToken);
            if (evidenceValidator.ValidateTransactionOperation(authoritativeComposition, composition,
                validationContext, CharacterOperationEvidencePhase.ConfirmCandidate, operation.OperationKind) is not null)
            {
                throw new InvalidCharacterStateException("A confirmation cannot claim a direct operation intent.");
            }
        }
        var navigation = acceptedCharacter.Navigation
            ?? throw new InvalidOperationException("Accepted Character edits require initialized navigation.");
        var serializedComposition = JsonSerializer.Serialize(composition, composition.GetType());
        var serializedNavigation = JsonSerializer.Serialize(navigation, _jsonOptions);
        var changed = await context.Set<CharacterBuildRecord>()
            .Where(state => state.CharacterId == character.Id
                && state.Revision == operation.ExpectedRevision
                && state.Character.OwnerId == ownerId
                && state.PackId == operation.ExpectedContent.PackId
                && state.PackVersion == operation.ExpectedContent.PackVersion
                && state.CharacterElementId == operation.ExpectedContent.CharacterElementId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(state => state.Composition, serializedComposition)
                .SetProperty(state => state.NavigationJson, serializedNavigation)
                .SetProperty(state => state.Revision, acceptedRevision)
                .SetProperty(state => state.Status, CharacterEditOperationStatuses.Pending)
                .SetProperty(state => state.OperationId, operation.OperationId)
                .SetProperty(state => state.Failure, (string?)null)
                .SetProperty(state => state.Sheet, (string?)null)
                .SetProperty(state => state.SheetRevision, (long?)null),
                cancellationToken);
        if (changed == 0)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return await MarkStaleAfterRaceAsync(character.Id.Value, ownerId, operation, cancellationToken);
        }

        var accepted = await context.Set<CharacterEditOperationRecord>()
            .Where(item => item.CharacterId == character.Id
                && item.OperationId == operation.OperationId
                && item.FingerprintVersion == 2
                && item.Fingerprint == operation.Fingerprint
                && item.OperationKind == operation.OperationKind
                && item.ExpectedRevision == operation.ExpectedRevision
                && item.OperationOrigin == record.OperationOrigin
                && item.CapabilityPayload == record.CapabilityPayload
                && item.CapabilityPayloadDigest == record.CapabilityPayloadDigest
                && !item.RetainedAsEvidence
                && item.LifecycleState == CharacterEditOperationLifecycle.PreviewReady)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.LifecycleState, CharacterEditOperationLifecycle.Accepted)
                .SetProperty(item => item.Revision, acceptedRevision)
                .SetProperty(item => item.Status, CharacterEditOperationStatuses.Pending)
                .SetProperty(item => item.RetainedAsEvidence, retainAsEvidence),
                cancellationToken);
        if (accepted == 0)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            var terminal = await FindOperationAsync(
                character.Id.Value, ownerId, operation.OperationId, cancellationToken);
            if (terminal is not null && terminal is not CharacterPreviewOperation
                { LifecycleState: CharacterEditOperationLifecycle.PreviewReady })
            {
                return ResolveLifecycleRetry(terminal, operation);
            }

            throw new CharacterOperationConflictException();
        }

        var root = await context.Set<Character>().SingleAsync(
            item => item.Id == character.Id, cancellationToken);
        context.Entry(root).Property(item => item.Name).CurrentValue = acceptedCharacter.Name;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        CharacterRevisionMetrics.Record("preview", acceptedRevision);

        var acceptedRecord = await FindOperationAsync(
            character.Id.Value, ownerId, operation.OperationId, cancellationToken);
        return acceptedRecord is CharacterAcceptedOperationReceipt receipt
            ? receipt
            : throw new InvalidCharacterStateException("The accepted operation receipt is missing.");
    }

    private void ValidateFinalCandidate(Character character, EditAcceptanceCandidate acceptance)
    {
        var build = character.Build!;
        var ruleset = rulesets.GetRequired(build.RulesetId);
        if (ruleset is IRequiredContextualCompositionContentValidation contextualPolicy
            && contextualPolicy.RequiredContextualValidatorFor(build.Content) is not null)
        {
            CharacterReconstitution.ValidatePersistedContent(ruleset, build.Content, build.Composition,
                contentValidatorResolver, contextualFactory: digest => CharacterCompositionValidationContext.Tentative(
                    character.Id.Value, character.OwnerId, build.RulesetId, build.Content, digest, acceptance,
                    migrationCandidate: false));
        }
    }

    public async Task<CharacterOperationResult> CancelPreviewAsync(
        Guid characterId,
        Guid ownerId,
        CharacterEditOperationRequest operation,
        CancellationToken cancellationToken)
    {
        ValidateOperation(operation);
        if (characterId == Guid.Empty || ownerId == Guid.Empty)
        {
            throw new ArgumentException("A valid Character and owner identity are required.");
        }

        using var activity = CharactersInstrumentation.StartActivity("Character.Persistence.CancelOperation");
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancellationToken);
        var record = await FindOwnedRecordAsync(
            context, characterId, ownerId, operation.OperationId, cancellationToken);
        if (record is null)
        {
            throw new CharacterOperationConflictException();
        }

        record.ValidateLifecycle();
        ValidatePayloadDigest(record);
        ValidateMatches(record, operation);
        if (record.LifecycleState != CharacterEditOperationLifecycle.PreviewReady)
        {
            return ToResult(record);
        }

        await TrySetPreviewStateAsync(
            context, record, CharacterEditOperationLifecycle.PreviewCancelled, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await FindOperationAsync(characterId, ownerId, operation.OperationId, cancellationToken)
            ?? throw new InvalidCharacterStateException("The operation disappeared after its state transition.");
    }

    public async Task CompleteAsync(Guid characterId, long revision, Guid operationId, string? sheet, string? failure, CancellationToken cancellationToken)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Persistence.CompleteEdit");
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var id = new CharacterId(characterId);
        var operation = await context.Set<CharacterEditOperationRecord>()
            .SingleAsync(record => record.CharacterId == id && record.OperationId == operationId, cancellationToken);
        operation.ValidateLifecycle();
        if (operation.LifecycleState != CharacterEditOperationLifecycle.Accepted)
        {
            throw new InvalidOperationException("A preview operation cannot complete accepted-edit processing.");
        }

        if (operation.Status != CharacterEditOperationStatuses.Pending)
        {
            return;
        }

        var state = await context.Set<CharacterBuildRecord>().SingleAsync(record => record.CharacterId == id, cancellationToken);
        operation.Status = failure is null
            ? CharacterEditOperationStatuses.Ready
            : CharacterEditOperationStatuses.Failed;
        operation.Sheet = sheet;
        operation.Failure = failure;
        if (state.Revision == revision && state.OperationId == operationId)
        {
            state.Status = operation.Status;
            state.Failure = failure;
            state.Sheet = sheet;
            state.SheetRevision = failure is null ? revision : null;
        }
        try { await context.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException)
        {
            // A later edit won; retain this operation's outcome without publishing its obsolete cache.
            context.ChangeTracker.Clear();
            operation = await context.Set<CharacterEditOperationRecord>().SingleAsync(
                record => record.CharacterId == id && record.OperationId == operationId, cancellationToken);
            operation.ValidateLifecycle();
            if (operation.LifecycleState != CharacterEditOperationLifecycle.Accepted)
            {
                throw new InvalidOperationException("A preview operation cannot complete accepted-edit processing.");
            }

            if (operation.Status != CharacterEditOperationStatuses.Pending)
            {
                return;
            }

            operation.Status = failure is null
                ? CharacterEditOperationStatuses.Ready
                : CharacterEditOperationStatuses.Failed;
            operation.Sheet = sheet;
            operation.Failure = failure;
            await context.SaveChangesAsync(cancellationToken);
        }
        logger.LogInformation("Completed Character {CharacterId} revision {Revision} with status {Status}", characterId, revision, operation.Status);
    }

    public async Task FailInterruptedAsync(CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var operations = await context.Set<CharacterEditOperationRecord>().ToListAsync(cancellationToken);
        foreach (var operation in operations)
        {
            operation.ValidateLifecycle();
        }

        var pending = operations.Where(operation =>
            operation.LifecycleState == CharacterEditOperationLifecycle.Accepted
            && operation.Status == CharacterEditOperationStatuses.Pending).ToList();
        foreach (var operation in pending)
        {
            operation.Status = CharacterEditOperationStatuses.Failed;
            operation.Failure = "Calculation was interrupted by an application restart. Submit an edit to recalculate.";
        }
        var buildsPending = await context.Set<CharacterBuildRecord>().Where(record => record.Status == "pending").ToListAsync(cancellationToken);
        foreach (var state in buildsPending)
        {
            state.Status = "failed";
            state.Failure = "Calculation was interrupted by an application restart. Submit an edit to recalculate.";
            state.Sheet = null;
            state.SheetRevision = null;
        }
        await context.SaveChangesAsync(cancellationToken);
        if (pending.Count > 0)
        {
            logger.LogWarning("Explicitly failed {OperationCount} interrupted Character calculations", pending.Count);
        }
    }

    private async Task<CharacterOperationResult> MarkStaleAfterRaceAsync(
        Guid characterId,
        Guid ownerId,
        CharacterEditOperationRequest operation,
        CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancellationToken);
        var current = await context.Set<CharacterBuildRecord>().AsNoTracking()
            .Include(state => state.Character)
            .SingleOrDefaultAsync(state => state.CharacterId == new CharacterId(characterId)
                && state.Character.OwnerId == ownerId, cancellationToken);
        if (current is null)
        {
            throw new CharacterOperationConflictException();
        }

        if (current.Revision != operation.ExpectedRevision
            || !ContentMatches(current, operation.ExpectedContent))
        {
            var record = await FindOwnedRecordAsync(
                context, characterId, ownerId, operation.OperationId, cancellationToken)
                ?? throw new CharacterOperationConflictException();
            record.ValidateLifecycle();
            ValidatePayloadDigest(record);
            ValidateMatches(record, operation);
            await TrySetPreviewStateAsync(
                context, record, CharacterEditOperationLifecycle.PreviewStale, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return await FindOperationAsync(characterId, ownerId, operation.OperationId, cancellationToken)
                ?? throw new InvalidCharacterStateException("The operation disappeared after its state transition.");
        }

        await transaction.RollbackAsync(CancellationToken.None);
        var terminal = await FindOperationAsync(characterId, ownerId, operation.OperationId, cancellationToken);
        if (terminal is not null && terminal is not CharacterPreviewOperation
            { LifecycleState: CharacterEditOperationLifecycle.PreviewReady })
        {
            return ResolveLifecycleRetry(terminal, operation);
        }

        throw new CharacterOperationConflictException();
    }

    private static async Task<CharacterEditOperationRecord?> FindOwnedRecordAsync(
        CharactersContext context,
        Guid characterId,
        Guid ownerId,
        Guid operationId,
        CancellationToken cancellationToken)
    {
        return await (from record in context.Set<CharacterEditOperationRecord>()
                      join character in context.Set<Character>() on record.CharacterId equals character.Id
                      where record.CharacterId == new CharacterId(characterId)
                          && record.OperationId == operationId
                          && character.OwnerId == ownerId
                      select record)
                .SingleOrDefaultAsync(cancellationToken);
    }

    private static async Task<int> TrySetPreviewStateAsync(
        CharactersContext context,
        CharacterEditOperationRecord record,
        string lifecycleState,
        CancellationToken cancellationToken)
    {
        return await context.Set<CharacterEditOperationRecord>()
                .Where(item => item.CharacterId == record.CharacterId
                    && item.OperationId == record.OperationId
                    && item.FingerprintVersion == 2
                    && item.Fingerprint == record.Fingerprint
                    && !item.RetainedAsEvidence
                    && item.LifecycleState == CharacterEditOperationLifecycle.PreviewReady)
                .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.LifecycleState, lifecycleState),
                    cancellationToken);
    }

    private static CharacterOperationResult ResolvePrepareRetry(
        CharacterOperationResult result,
        CharacterEditOperationRequest operation,
        string origin)
    {
        if (origin != CharacterEditOperationOrigins.Preview
            || result is CharacterLegacyOperationReceipt
            || result.FingerprintVersion != 2
            || result.Fingerprint != operation.Fingerprint
            || result is not (CharacterAcceptedOperationReceipt or CharacterPreviewOperation))
        {
            throw new CharacterOperationConflictException();
        }

        var matches = result switch
        {
            CharacterAcceptedOperationReceipt accepted =>
                accepted.OperationKind == operation.OperationKind
                && accepted.ExpectedRevision == operation.ExpectedRevision,
            CharacterPreviewOperation preview =>
                preview.OperationKind == operation.OperationKind
                && preview.ExpectedRevision == operation.ExpectedRevision,
            _ => false
        };
        return matches ? result : throw new CharacterOperationConflictException();
    }

    private static CharacterOperationResult ResolveLifecycleRetry(
        CharacterOperationResult result,
        CharacterEditOperationRequest operation)
    {
        return ResolvePrepareRetry(result, operation, CharacterEditOperationOrigins.Preview);
    }

    private async Task<(CharacterOperationResult Result, string Origin)?> FindOperationForPrepareAsync(
        Guid characterId,
        Guid ownerId,
        Guid operationId,
        CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var operation = await (from record in context.Set<CharacterEditOperationRecord>()
                               join character in context.Set<Character>() on record.CharacterId equals character.Id
                               where record.CharacterId == new CharacterId(characterId)
                                   && record.OperationId == operationId && character.OwnerId == ownerId
                               select record)
            .SingleOrDefaultAsync(cancellationToken);
        if (operation is null)
        {
            return null;
        }

        operation.ValidateLifecycle();
        ValidatePayloadDigest(operation);
        var result = operation.FingerprintVersion == 1
            ? new CharacterLegacyOperationReceipt(
                operation.OperationId,
                operation.Fingerprint,
                operation.Revision!.Value,
                operation.Status!)
            : ToResult(operation);
        return (result, operation.OperationOrigin);
    }

    private static void ValidateMatches(
        CharacterEditOperationRecord record,
        CharacterEditOperationRequest operation)
    {
        if (record.FingerprintVersion != 2
            || record.Fingerprint != operation.Fingerprint
            || record.OperationKind != operation.OperationKind
            || record.ExpectedRevision != operation.ExpectedRevision)
        {
            throw new CharacterOperationConflictException();
        }
    }

    private static void ValidateOperation(CharacterEditOperationRequest operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (operation.OperationId == Guid.Empty
            || string.IsNullOrWhiteSpace(operation.OperationKind)
            || operation.OperationKind.Length > 100
            || operation.ExpectedContent is null
            || operation.ExpectedRevision < 0
            || operation.ExpectedRevision == long.MaxValue
            || operation.Fingerprint is null
            || operation.Fingerprint.Length != 64
            || !operation.Fingerprint.All(Uri.IsHexDigit))
        {
            throw new ArgumentException("The version-2 Character operation identity is invalid.", nameof(operation));
        }
    }

    private static CharacterOperationResult ToResult(CharacterEditOperationRecord record)
    {
        record.ValidateLifecycle();
        ValidatePayloadDigest(record);
        if (record.FingerprintVersion == 3)
        {
            return CharacterMigrationStore.Receipt(record);
        }
        if (record.FingerprintVersion == 1)
        {
            return new CharacterLegacyOperationReceipt(
                record.OperationId, record.Fingerprint, record.Revision!.Value, record.Status!);
        }

        if (record.LifecycleState == CharacterEditOperationLifecycle.Accepted)
        {
            return new CharacterAcceptedOperationReceipt(
                record.OperationId,
                record.Fingerprint,
                record.OperationKind!,
                record.ExpectedRevision!.Value,
                record.Revision!.Value,
                record.Status!,
                record.CapabilityPayload,
                record.CapabilityPayloadDigest);
        }

        return new CharacterPreviewOperation(
            record.OperationId,
            record.Fingerprint,
            record.OperationKind!,
            record.ExpectedRevision!.Value,
            record.LifecycleState,
            record.CapabilityPayload!,
            record.CapabilityPayloadDigest!);
    }

    private static void ValidatePayloadDigest(CharacterEditOperationRecord record)
    {
        if (record.CapabilityPayload is not null
            && !string.Equals(
                CharacterOperationPayload.Digest(record.CapabilityPayload),
                record.CapabilityPayloadDigest,
                StringComparison.Ordinal))
        {
            throw new InvalidCharacterStateException("Saved Character operation payload integrity is invalid.");
        }
    }

    private static bool ContentMatches(CharacterBuildRecord record, CharacterContentBinding content)
    {
        return record.PackId == content.PackId
                && record.PackVersion == content.PackVersion
                && record.CharacterElementId == content.CharacterElementId;
    }
}

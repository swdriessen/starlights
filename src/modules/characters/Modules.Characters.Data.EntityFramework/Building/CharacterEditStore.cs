using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;

namespace Starlights.Modules.Characters.Data.EntityFramework.Building;

internal sealed class CharacterEditStore(IDbContextFactory<CharactersContext> factory, CharacterRulesets rulesets,
    IPersistedCompositionContentValidatorResolver contentValidatorResolver,
    ILogger<CharacterEditStore> logger) : ICharacterEditStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true
    };

    public async Task<CharacterEditState?> ReadAsync(Guid characterId, Guid ownerId, CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var id = new CharacterId(characterId);
        var state = await CharacterReconstitution.ReadOwnedAsync(context, characterId, ownerId, cancellationToken);
        if (state is null)
        {
            return null;
        }

        var rulesetId = CharacterReconstitution.ReadRulesetId(state);
        CharacterReconstitution.ReadName(state);
        if (rulesetId is null)
        {
            throw new UnsupportedCharacterBuildException("Legacy Characters do not support build operations.");
        }

        if (!state.HasBuildRecord)
        {
            throw new InvalidCharacterStateException("Saved Character initialization state is missing.");
        }

        if (!rulesets.Contains(rulesetId))
        {
            throw new UnsupportedCharacterBuildException("The saved Character's Ruleset policy is unavailable.");
        }

        var ruleset = rulesets.GetRequired(rulesetId);
        if (rulesetId != ruleset.Id)
        {
            throw new InvalidCharacterStateException("Saved Character Ruleset is not canonical.");
        }

        var character = CharacterReconstitution.Reconstitute(
            state, id, ownerId, ruleset, contentValidatorResolver);
        return new(character, state.ReadRevision(), state.ReadStatus(), state.ReadOperationId(),
            state.ReadFailure(), state.ReadSheet(), state.ReadSheetRevision());
    }

    public async Task<CharacterAcceptedOperation?> FindOperationAsync(Guid characterId, Guid ownerId, Guid operationId, CancellationToken cancellationToken)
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
        if (operation.LifecycleState != CharacterEditOperationLifecycle.Accepted)
        {
            throw new InvalidOperationException("A preview operation cannot be replayed as an accepted receipt.");
        }

        if (operation.FingerprintVersion != 1)
        {
            throw new InvalidCharacterStateException(
                "A version-2 operation requires the lifecycle-aware replay path.");
        }

        return new(operation.OperationId, operation.Revision!.Value, operation.Fingerprint, operation.Status!,
            operation.FingerprintVersion, operation.OperationKind);
    }

    public async Task<bool> AcceptAsync(Character character, long expectedRevision, Guid operationId, string fingerprint, CancellationToken cancellationToken)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Persistence.AcceptEdit");
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var state = await context.Set<CharacterBuildRecord>().Include(record => record.Character)
            .SingleOrDefaultAsync(record => record.CharacterId == character.Id && record.Character.OwnerId == character.OwnerId, cancellationToken);
        if (state is null || state.Revision != expectedRevision) return false;
        var build = character.Build!;
        rulesets.GetRequired(build.RulesetId).Validate(build.Composition);
        state.Composition = JsonSerializer.Serialize(build.Composition, build.Composition.GetType());
        state.NavigationJson = character.Navigation is null
            ? throw new InvalidOperationException("Accepted Character edits require initialized navigation.")
            : JsonSerializer.Serialize(character.Navigation, JsonOptions);
        context.Entry(state.Character).Property(root => root.Name).CurrentValue = character.Name;
        state.Revision = checked(expectedRevision + 1);
        state.Status = "pending";
        state.OperationId = operationId;
        state.Failure = null;
        state.Sheet = null;
        state.SheetRevision = null;
        context.Add(new CharacterEditOperationRecord
        {
            CharacterId = character.Id,
            OperationId = operationId,
            Revision = state.Revision,
            Fingerprint = fingerprint,
            FingerprintVersion = 1,
            OperationKind = null,
            ExpectedRevision = null,
            LifecycleState = CharacterEditOperationLifecycle.Accepted,
            Status = CharacterEditOperationStatuses.Pending
        });
        try
        {
            // EF's transaction includes both the revision-guarded update and the receipt.
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException) { return false; }
        catch (DbUpdateException)
        {
            // A unique operation/revision race must be reported as conflict, not overwrite.
            await using var check = await factory.CreateDbContextAsync(cancellationToken);
            if (await check.Set<CharacterEditOperationRecord>().AnyAsync(record => record.CharacterId == character.Id
                && (record.OperationId == operationId || record.Revision == expectedRevision + 1), cancellationToken)) return false;
            throw;
        }
        logger.LogInformation("Accepted Character {CharacterId} revision {Revision} operation {OperationId}", character.Id, state.Revision, operationId);
        return true;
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

        if (operation.Status != CharacterEditOperationStatuses.Pending) return;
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

            if (operation.Status != CharacterEditOperationStatuses.Pending) return;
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
        if (pending.Count > 0) logger.LogWarning("Explicitly failed {OperationCount} interrupted Character calculations", pending.Count);
    }
}

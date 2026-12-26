using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Platform.Hosting;

namespace Starlights.Modules.Characters.Endpoints.Building;

internal sealed class CharacterBuildWorkflows(ICurrentUser user, ICharacterEditStore store, ICharacterBuildPolicyResolver mechanics,
    ICharacterSheetCalculation calculation, ICharacterBuildNotifications notifications, ILogger<CharacterBuildWorkflows> logger,
    IEnumerable<ICharacterCompositionReconcilerResolver> reconcilerResolvers,
    ICharacterOwnedSnapshotReader snapshots, ICharacterBuildSnapshotProjector projector)
    : ICharacterBuildWorkflows, ICharacterCapabilityEditCoordinator
{
    private Guid OwnerId => user.UserId ?? throw new InvalidOperationException("Authenticated Character access is required.");

    public async Task<CharacterBuildResponse?> GetAsync(Guid characterId, CancellationToken cancellationToken)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Build.Read");
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        return state is null ? null : Snapshot(state);
    }
    public async Task<CharacterBuildResponse?> EditAsync(Guid characterId, ICharacterEditRequest request, CancellationToken cancellationToken)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Edit");
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null)
        {
            return null;
        }

        var character = state.Character;
        var build = character.Build
            ?? throw new CharacterBuildUnsupportedException();
        ICharacterBuildRules rules;
        using (CharactersInstrumentation.StartActivity("Character.Build.ValidatePinnedState"))
        {
            rules = mechanics.ValidatePinnedState(build.RulesetId, build.Content, build.Composition);
        }
        activity?.SetTag("character.edit.kind", request.GetType().Name);
        activity?.SetTag("character.revision", state.Revision);
        if (request.ExpectedRevision < 0 || request.ExpectedRevision == long.MaxValue || request.OperationId == Guid.Empty)
        {
            throw new CharacterRequestException("A valid expected revision and operation identity are required.");
        }

        var operationKind = $"character-build-edit:{request.GetType().Name}";
        var fingerprint = CharacterOperationFingerprint.Create(
            characterId, operationKind, build.Content, request.ExpectedRevision, request);
        var operation = new CharacterEditOperationRequest(
            request.OperationId, operationKind, build.Content, request.ExpectedRevision, fingerprint);
        var legacyFingerprint = LegacyFingerprint(request);
        var prior = await store.FindOperationAsync(characterId, OwnerId, request.OperationId, cancellationToken);
        if (prior is not null)
        {
            if (!MatchesDirectReplay(prior, operation, legacyFingerprint))
            {
                throw new CharacterRevisionConflictException();
            }

            // Return a fresh authoritative read, but never relabel a later revision as this operation's acceptance.
            return Snapshot((await store.ReadAsync(characterId, OwnerId, cancellationToken))!)
                with { AcceptedRevision = AcceptedRevision(prior) };
        }
        if (state.Revision != request.ExpectedRevision)
        {
            throw new CharacterRevisionConflictException();
        }

        var acceptance = EditAcceptanceCandidate.Create(request.OperationId, request.ExpectedRevision);
        var initialStage = projector.Summarize(rules, build.Composition).StageIds.FirstOrDefault()
            ?? throw new CharacterBuildUnsupportedException();
        character.EnsureNavigation(initialStage, acceptance);
        var resolvers = reconcilerResolvers.ToArray();
        if (resolvers.Length > 1)
        {
            throw new InvalidOperationException("Composition reconciliation is ambiguous.");
        }
        var reconciler = resolvers.SingleOrDefault()?.Resolve(build.RulesetId, build.Content, build.Composition.GetType());
        using (var mutation = CharactersInstrumentation.StartActivity("Character.Build.Mutate"))
        {
            try
            {
                switch (request)
                {
                    case RecordCharacterChoiceRequest choice when !string.IsNullOrWhiteSpace(choice.SelectionId) && choice.Answers is not null:
                        character.RecordChoice(rules, choice.SelectionId, choice.Answers, acceptance, reconciler); break;
                    case SaveCharacterNavigationRequest navigation when !string.IsNullOrWhiteSpace(navigation.LastStageId):
                        if (!projector.Summarize(rules, build.Composition).StageIds.Contains(navigation.LastStageId, StringComparer.Ordinal))
                        {
                            throw new CharacterRequestException("The selected build stage is unavailable.");
                        }

                        character.SetLastStage(navigation.LastStageId, acceptance);
                        break;
                    case SaveCharacterDetailsRequest details:
                        character.SetDetails(new(details.Concept, details.Appearance, details.Personality, details.Backstory), acceptance);
                        break;
                    case SetCharacterSourcesRequest sources when sources.SourceIds is not null:
                        character.SetSourceRestrictions(rules, sources.SourceIds, acceptance, reconciler);
                        break;
                    case SetCharacterOptionRequest option when !string.IsNullOrWhiteSpace(option.OfferId):
                        character.SetCharacterOptionOverride(rules, option.OfferId, option.Override, acceptance, reconciler);
                        break;
                    case AssignCharacterAbilitiesRequest abilities when abilities.Inputs is not null:
                        character.AssignAbilityScores(rules, abilities.Inputs, acceptance, reconciler); break;
                    case ChangeCharacterAbilityGenerationRequest generation when !string.IsNullOrWhiteSpace(generation.Method):
                        if (rules is not ICharacterAbilityGenerationRules generationRules)
                        {
                            throw new CharacterBuildUnsupportedException();
                        }

                        if (projector.RequiresAbilityReplacementConfirmation(
                                rules, character.Build!.Composition, generation.Method, generation.Reroll)
                            && !generation.ConfirmReplacement)
                        {
                            throw new CharacterRequestException("Confirm replacing the current ability assignments or rolled results.");
                        }

                        character.ChangeAbilityGeneration(generationRules, generation.Method, generation.Reroll, acceptance, reconciler); break;
                    case ClaimCharacterEquipmentRequest claim when !string.IsNullOrWhiteSpace(claim.SelectionId):
                        character.ClaimEquipment(rules, claim.SelectionId, acceptance, reconciler); break;
                    case EquipCharacterRequest equipment:
                        character.Equip(rules, equipment.ArmorId, equipment.WeaponId, acceptance, reconciler); break;
                    case NameCharacterRequest name:
                        character.Rename(name.Name, acceptance); break;
                    default: throw new CharacterRequestException("The named action's input is incomplete.");
                }
                mutation?.SetStatus(ActivityStatusCode.Ok);
            }
            catch (ArgumentException exception) when (request is AssignCharacterAbilitiesRequest or ChangeCharacterAbilityGenerationRequest)
            {
                mutation?.SetStatus(ActivityStatusCode.Error);
                throw new CharacterRequestException(exception.Message);
            }
            catch (ArgumentException)
            {
                mutation?.SetStatus(ActivityStatusCode.Error);
                throw new CharacterRequestException("The named action's input is invalid.");
            }
            catch (Exception)
            {
                mutation?.SetStatus(ActivityStatusCode.Error);
                throw;
            }
        }
        if (!await store.AcceptAsync(character, operation, cancellationToken))
        {
            prior = await store.FindOperationAsync(characterId, OwnerId, request.OperationId, cancellationToken);
            if (prior is null || !MatchesDirectReplay(prior, operation, legacyFingerprint))
            {
                throw new CharacterRevisionConflictException();
            }

            return Snapshot((await store.ReadAsync(characterId, OwnerId, cancellationToken))!)
                with { AcceptedRevision = AcceptedRevision(prior) };
        }
        var revision = acceptance.AcceptedRevision;
        activity?.SetTag("character.revision", revision);
        await CompleteAcceptedAsync(characterId, request.OperationId, revision, character, rules);
        return Snapshot((await store.ReadAsync(characterId, OwnerId, CancellationToken.None))!) with { AcceptedRevision = revision };
    }

    public async Task<CharacterCapabilityEditResult?> EditAsync<TCommand>(
        Guid characterId, ICharacterCapabilityEditRequest request, TCommand command,
        CancellationToken cancellationToken)
    {
        return await EditCapabilityAsync(
                characterId,
                request,
                $"character-capability-edit:{request.GetType().Name}",
                request,
                command,
                true,
                cancellationToken);
    }

    public async Task<CharacterCapabilityEditResult?> EditLogicalOperationAsync<TCommand>(
        Guid characterId,
        ICharacterCapabilityEditRequest request,
        string operationKind,
        object fingerprintIntent,
        TCommand command,
        CancellationToken cancellationToken)
    {
        return await EditCapabilityAsync(
                characterId, request, operationKind, fingerprintIntent, command, false, cancellationToken);
    }

    private async Task<CharacterCapabilityEditResult?> EditCapabilityAsync<TCommand>(
        Guid characterId,
        ICharacterCapabilityEditRequest request,
        string operationKind,
        object fingerprintIntent,
        TCommand command,
        bool allowLegacyReplay,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(fingerprintIntent);
        if (string.IsNullOrWhiteSpace(operationKind))
        {
            throw new ArgumentException("A stable logical operation kind is required.", nameof(operationKind));
        }

        using var activity = CharactersInstrumentation.StartActivity("Character.CapabilityEdit");
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null)
        {
            return null;
        }

        var character = state.Character;
        var build = character.Build ?? throw new CharacterBuildUnsupportedException();
        ICharacterBuildRules rules;
        using (CharactersInstrumentation.StartActivity("Character.Build.ValidatePinnedState"))
        {
            rules = mechanics.ValidatePinnedState(build.RulesetId, build.Content, build.Composition);
        }
        activity?.SetTag("character.edit.kind", request.GetType().Name);
        activity?.SetTag("character.revision", state.Revision);
        if (request.OperationId == Guid.Empty)
        {
            throw new CharacterRequestException("A valid operation identity is required.");
        }

        var fingerprint = CharacterOperationFingerprint.Create(
            characterId, operationKind, request.ExpectedContent, request.ExpectedRevision, fingerprintIntent);
        var operation = new CharacterEditOperationRequest(
            request.OperationId, operationKind, request.ExpectedContent, request.ExpectedRevision, fingerprint);
        var legacyFingerprint = LegacyFingerprint(request);
        var prior = await store.FindOperationAsync(characterId, OwnerId, request.OperationId, cancellationToken);
        if (prior is not null)
        {
            if (!MatchesDirectReplay(prior, operation, allowLegacyReplay ? legacyFingerprint : null))
            {
                throw new CharacterCapabilityEditConflictException("character.operation-id-reuse");
            }

            var current = await snapshots.ReadAsync(characterId, cancellationToken);
            return CapabilityResult(current, AcceptedRevision(prior));
        }

        if (request.ExpectedContent is null || request.ExpectedRevision < 0
            || request.ExpectedRevision == long.MaxValue)
        {
            throw new CharacterRequestException("A valid expected revision and content binding are required.");
        }

        if (build.Content != request.ExpectedContent)
        {
            throw new CharacterCapabilityEditConflictException("character.content-changed");
        }

        if (state.Revision != request.ExpectedRevision)
        {
            throw new CharacterCapabilityEditConflictException("character.stale-revision");
        }

        var acceptance = EditAcceptanceCandidate.Create(request.OperationId, request.ExpectedRevision);
        var resolvers = reconcilerResolvers.ToArray();
        if (resolvers.Length > 1)
        {
            throw new InvalidOperationException("Composition reconciliation is ambiguous.");
        }

        var reconciler = resolvers.SingleOrDefault()?.Resolve(build.RulesetId, build.Content, build.Composition.GetType());
        if (reconciler is not ICharacterCompositionEdit<TCommand> edit)
        {
            throw new CharacterCapabilityEditConflictException("character.capability-unavailable");
        }

        var initialStage = projector.Summarize(rules, build.Composition).StageIds.FirstOrDefault()
            ?? throw new CharacterBuildUnsupportedException();
        character.EnsureNavigation(initialStage, acceptance);
        using (var mutation = CharactersInstrumentation.StartActivity("Character.Build.Mutate"))
        {
            try
            {
                character.ApplyCompositionEdit(rules, edit, command, acceptance, reconciler);
                mutation?.SetStatus(ActivityStatusCode.Ok);
            }
            catch (Exception)
            {
                mutation?.SetStatus(ActivityStatusCode.Error);
                throw;
            }
        }
        if (!await store.AcceptAsync(character, operation, cancellationToken))
        {
            prior = await store.FindOperationAsync(characterId, OwnerId, request.OperationId, cancellationToken);
            if (prior is null)
            {
                throw new CharacterCapabilityEditConflictException("character.stale-revision");
            }

            if (!MatchesDirectReplay(prior, operation, allowLegacyReplay ? legacyFingerprint : null))
            {
                throw new CharacterCapabilityEditConflictException("character.operation-id-reuse");
            }

            var current = await snapshots.ReadAsync(characterId, cancellationToken);
            return CapabilityResult(current, AcceptedRevision(prior));
        }

        var revision = acceptance.AcceptedRevision;
        activity?.SetTag("character.revision", revision);
        await CompleteAcceptedAsync(characterId, request.OperationId, revision, character, rules);
        var completed = await snapshots.ReadAsync(characterId, CancellationToken.None);
        return CapabilityResult(completed, revision);
    }

    public Task<CharacterOperationResult?> FindOperationAsync(
        Guid characterId, Guid operationId, CancellationToken cancellationToken)
    {
        return store.FindOperationAsync(characterId, OwnerId, operationId, cancellationToken);
    }

    public async Task<CharacterCapabilityOperationResult?> PreparePreviewAsync(
        Guid characterId,
        CharacterEditOperationRequest operation,
        Func<CharacterEditState, CancellationToken, Task<string>> generatePayload,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(generatePayload);
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null)
        {
            return null;
        }

        var result = await store.PreparePreviewAsync(
            characterId,
            OwnerId,
            operation,
            token => generatePayload(state, token),
            cancellationToken);
        var current = await snapshots.ReadAsync(characterId, cancellationToken);
        return current is null ? null : new(current, result);
    }

    public async Task<CharacterCapabilityOperationResult?> ConfirmPreviewAsync(
        Guid characterId,
        CharacterEditOperationRequest operation,
        Func<Character, string, EditAcceptanceCandidate, CancellationToken, Task<Character>> applyPreparedOperation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(applyPreparedOperation);
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null)
        {
            return null;
        }

        var prior = await store.FindOperationAsync(
            characterId, OwnerId, operation.OperationId, cancellationToken);
        if (prior is null)
        {
            throw new CharacterOperationConflictException();
        }

        Character? applied = null;
        var result = await store.ConfirmPreviewAsync(
            state.Character,
            OwnerId,
            operation,
            async (character, payload, acceptance, token) =>
            {
                applied = await applyPreparedOperation(character, payload, acceptance, token);
                return applied;
            },
            cancellationToken);
        if (result is CharacterAcceptedOperationReceipt
            && prior is CharacterPreviewOperation
                { LifecycleState: CharacterEditOperationLifecycle.PreviewReady }
            && applied is not null)
        {
            var build = applied.Build
                ?? throw new CharacterBuildUnsupportedException();
            var rules = mechanics.ValidatePinnedState(
                build.RulesetId, build.Content, build.Composition);
            await CompleteAcceptedAsync(
                characterId,
                operation.OperationId,
                checked(operation.ExpectedRevision + 1),
                applied,
                rules);
        }

        var current = await snapshots.ReadAsync(characterId, CancellationToken.None);
        return current is null ? null : new(current, result);
    }

    public async Task<CharacterCapabilityOperationResult?> CancelPreviewAsync(
        Guid characterId,
        CharacterEditOperationRequest operation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (await snapshots.ReadAsync(characterId, cancellationToken) is null)
        {
            return null;
        }

        var result = await store.CancelPreviewAsync(
            characterId, OwnerId, operation, cancellationToken);
        var current = await snapshots.ReadAsync(characterId, cancellationToken);
        return current is null ? null : new(current, result);
    }

    private CharacterCapabilityEditResult? CapabilityResult(CharacterEditState? state, long acceptedRevision)
    {
        if (state is null)
        {
            return null;
        }

        var build = state.Character.Build ?? throw new CharacterBuildUnsupportedException();
        _ = mechanics.ValidatePinnedState(build.RulesetId, build.Content, build.Composition);
        return new(state, acceptedRevision);
    }

    private async Task CompleteAcceptedAsync(Guid characterId, Guid operationId, long revision,
        Character character, ICharacterBuildRules rules)
    {
        // After the atomic acceptance boundary, browser disconnect/sign-out cannot cancel the calculation or its durable outcome.
        await NotifySafelyAsync(characterId, OwnerId, revision, "pending");
        string? sheet = null, failure = null;
        using (var activity = CharactersInstrumentation.StartActivity("Character.Build.Calculate"))
        {
            try
            {
                var composition = character.Build!.Composition;
                var calculated = await calculation.CalculateAsync(rules, composition);
                if (calculated is not null)
                {
                    sheet = JsonSerializer.Serialize(calculated);
                }
                activity?.SetStatus(ActivityStatusCode.Ok);
            }
            catch (Exception)
            {
                activity?.SetStatus(ActivityStatusCode.Error);
                failure = "Calculation failed. Submit an edit to recalculate.";
                logger.LogWarning("Calculation failed for Character {CharacterId} revision {Revision}", characterId, revision);
            }
        }
        await store.CompleteAsync(characterId, revision, operationId, sheet, failure, CancellationToken.None);
        await NotifySafelyAsync(characterId, OwnerId, revision, failure is null ? "ready" : "failed");
    }

    private async Task NotifySafelyAsync(Guid characterId, Guid ownerId, long revision, string status)
    {
        try { await notifications.ChangedAsync(ownerId, characterId, revision, status); }
        catch (Exception) { logger.LogWarning("Character invalidation delivery failed for {CharacterId} revision {Revision}", characterId, revision); }
    }

    private CharacterBuildResponse Snapshot(CharacterEditState state)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Build.Project");
        var build = state.Character.Build!;
        var rules = mechanics.ValidatePinnedState(build.RulesetId, build.Content, build.Composition);
        return projector.Project(state, rules);
    }

    private static bool MatchesDirectReplay(
        CharacterOperationResult result,
        CharacterEditOperationRequest operation,
        string? legacyFingerprint)
    {
        return result switch
        {
            CharacterLegacyOperationReceipt legacy => legacyFingerprint is not null && legacy.Fingerprint == legacyFingerprint,
            CharacterAcceptedOperationReceipt accepted =>
                accepted.Fingerprint == operation.Fingerprint
                && accepted.OperationKind == operation.OperationKind
                && accepted.ExpectedRevision == operation.ExpectedRevision,
            _ => false
        };
    }

    private static long AcceptedRevision(CharacterOperationResult result)
    {
        return result switch
        {
            CharacterLegacyOperationReceipt legacy => legacy.AcceptedRevision,
            CharacterAcceptedOperationReceipt accepted => accepted.AcceptedRevision,
            _ => throw new CharacterRevisionConflictException()
        };
    }

    private static string LegacyFingerprint(ICharacterEditRequest request)
    {
        var raw = JsonSerializer.SerializeToElement(request, request.GetType());
        string Canonical(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.Object => "{" + string.Join(",", element.EnumerateObject().OrderBy(property => property.Name, StringComparer.Ordinal)
                .Select(property => JsonSerializer.Serialize(property.Name) + ":" + Canonical(property.Value))) + "}",
            JsonValueKind.Array => "[" + string.Join(",", element.EnumerateArray().Select(Canonical)) + "]",
            _ => element.GetRawText()
        };
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.GetType().Name + Canonical(raw))));
    }
}

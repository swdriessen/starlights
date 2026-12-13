using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Building;
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.Projection.AuthoredAdvancementProjection;
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.Requests.AuthoredAdvancementRequests;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement.Operations;

internal static class AuthoredAdvancementOperations
{
    internal const string OperationKind = "dnd-authored-advancement-level-edit:v1";

    internal static async Task<IResult> Lifecycle(Guid characterId, Guid operationId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
        DndAuthoredCapabilityDiscovery discovery, ICharacterBuildPolicyResolver policies,
        ICharacterBuildSnapshotProjector projector, bool confirm, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null) { return Results.NotFound(); }
        var provider = discovery.Resolve(state);
        if (provider is null) { return Unsupported(); }
        var request = await Read<AuthoredPreviewLifecycleRequest>(http, cancellationToken);
        if (operationId == Guid.Empty || request is null || request.ExpectedContent is null
            || request.ExpectedRevision < 0 || request.ExpectedRevision == long.MaxValue) { return Invalid(); }
        try
        {
            var prior = await edits.FindOperationAsync(characterId, operationId, cancellationToken);
            if (prior is null) { return Results.NotFound(); }
            var correction = IsCorrectionOperation(prior);
            var operationKind = correction
                ? AuthoredAdvancementCapabilityProvider.CorrectionOperationKind : OperationKind;
            var correctionPayload = correction ? CorrectionPayload(prior) : null;
            var levelPayload = correction ? null : Payload(prior);
            var intent = correction ? correctionPayload!.FingerprintIntent() : levelPayload!.FingerprintIntent();
            var payloadValid = correction
                ? ValidCorrectionLifecycle(correctionPayload!, characterId, state.Character.OwnerId,
                    request.ExpectedContent, request.ExpectedRevision, provider)
                : ValidLevelLifecycle(levelPayload!, characterId, state.Character.OwnerId,
                    request.ExpectedContent, request.ExpectedRevision, provider);
            if (!payloadValid || prior.Fingerprint != CharacterOperationFingerprint.Create(characterId,
                    operationKind, request.ExpectedContent, request.ExpectedRevision, intent))
            {
                return Problem(409, "character.operation-conflict");
            }
            var operation = new CharacterEditOperationRequest(operationId, operationKind, request.ExpectedContent,
                request.ExpectedRevision, prior.Fingerprint);
            CharacterCapabilityOperationResult? result;
            if (confirm)
            {
                result = await edits.ConfirmPreviewAsync(characterId, operation, (character, saved, acceptance, _) =>
                {
                    var build = character.Build!;
                    var rules = policies.ValidatePinnedState(build.RulesetId, build.Content, build.Composition);
                    var stage = projector.Summarize(rules, build.Composition).StageIds.FirstOrDefault()
                        ?? throw new CharacterCapabilityEditConflictException("character.capability-unavailable");
                    character.EnsureNavigation(stage, acceptance);
                    if (correction)
                    {
                        character.ApplyCompositionEdit(rules,
                            (ICharacterCompositionEdit<AuthoredGainCorrectionPayload>)provider,
                            AuthoredGainCorrectionPayload.Deserialize(saved), acceptance, provider);
                    }
                    else
                    {
                        character.ApplyCompositionEdit(rules,
                            (ICharacterCompositionEdit<AuthoredHitPointPreviewPayload>)provider,
                            AuthoredHitPointPreviewPayload.Deserialize(saved), acceptance, provider);
                    }
                    return Task.FromResult(character);
                }, cancellationToken);
            }
            else
            {
                result = await edits.CancelPreviewAsync(characterId, operation, cancellationToken);
            }
            return result is null ? Results.NotFound()
                : Results.Ok(ProjectOperation(characterId, result, request.ExpectedContent, request.ExpectedRevision,
                    provider, policies));
        }
        catch (CharacterOperationConflictException) { return Problem(409, "character.operation-conflict"); }
        catch (CharacterCapabilityEditConflictException exception) { return Problem(409, exception.Code); }
        catch (ArgumentException) { return Invalid(); }
    }

    private static void VerifyCorrectionPayload(AuthoredGainCorrectionPayload payload, Guid characterId,
        Guid ownerId, AuthoredGainCorrectionRequest request, string fingerprint,
        AuthoredAdvancementCapabilityProvider provider)
    {
        if (!ValidCorrectionLifecycle(payload, characterId, ownerId, request.ExpectedContent,
                request.ExpectedRevision, provider)
            || payload.OriginalIntent != request.Intent()
            || fingerprint != CharacterOperationFingerprint.Create(characterId,
                AuthoredAdvancementCapabilityProvider.CorrectionOperationKind,
                request.ExpectedContent, request.ExpectedRevision, request.Intent()))
        {
            throw new CharacterOperationConflictException();
        }
    }

    internal static async Task<IResult> SubmitCorrection(Guid characterId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
        DndAuthoredCapabilityDiscovery discovery, ICharacterBuildPolicyResolver policies,
        ICharacterBuildSnapshotProjector projector, IHitPointDieRoller roller, bool preview,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null) { return Results.NotFound(); }
        var provider = discovery.Resolve(state);
        if (provider is null) { return Unsupported(); }
        var request = await Read<AuthoredGainCorrectionRequest>(http, cancellationToken);
        if (!ValidCorrection(request)
            || preview != (request!.Method == "application-roll"))
        {
            return Invalid();
        }
        try
        {
            var intent = request.Intent();
            var operation = new CharacterEditOperationRequest(request.OperationId,
                AuthoredAdvancementCapabilityProvider.CorrectionOperationKind, request.ExpectedContent,
                request.ExpectedRevision, CharacterOperationFingerprint.Create(characterId,
                    AuthoredAdvancementCapabilityProvider.CorrectionOperationKind,
                    request.ExpectedContent, request.ExpectedRevision, intent));
            var prepared = await edits.PreparePreviewAsync(characterId, operation, (current, _) =>
            {
                var context = CharacterCompositionValidationContext.Persisted(characterId,
                    current.Character.OwnerId, provider.RulesetId, provider.Content,
                    current.Revision, provider.ExpectedRawPackSha256);
                return Task.FromResult(provider.PrepareGainCorrection(current.Character.Build!.Composition,
                    context, intent, roller).Serialize());
            }, cancellationToken);
            if (prepared is null) { return Results.NotFound(); }
            if (preview || prepared.Operation is CharacterAcceptedOperationReceipt
                || prepared.Operation is CharacterPreviewOperation
                    { LifecycleState: not CharacterEditOperationLifecycle.PreviewReady })
            {
                return Results.Ok(ProjectOperation(characterId, prepared, request.ExpectedContent,
                    request.ExpectedRevision, provider, policies));
            }

            var payload = CorrectionPayload(prepared.Operation);
            VerifyCorrectionPayload(payload, characterId, prepared.State.Character.OwnerId, request,
                prepared.Operation.Fingerprint, provider);
            var confirmed = await edits.ConfirmPreviewAsync(characterId, operation,
                (character, saved, acceptance, _) =>
                {
                    var build = character.Build!;
                    var rules = policies.ValidatePinnedState(build.RulesetId, build.Content, build.Composition);
                    var stage = projector.Summarize(rules, build.Composition).StageIds.FirstOrDefault()
                        ?? throw new CharacterCapabilityEditConflictException("character.capability-unavailable");
                    character.EnsureNavigation(stage, acceptance);
                    character.ApplyCompositionEdit(rules,
                        (ICharacterCompositionEdit<AuthoredGainCorrectionPayload>)provider,
                        AuthoredGainCorrectionPayload.Deserialize(saved), acceptance, provider);
                    return Task.FromResult(character);
                }, cancellationToken);
            return confirmed is null ? Results.NotFound()
                : Results.Ok(ProjectOperation(characterId, confirmed, request.ExpectedContent,
                    request.ExpectedRevision, provider, policies));
        }
        catch (AuthoredEntryUnavailableException) { return Problem(409, "character.entry-unavailable"); }
        catch (CharacterOperationConflictException) { return Problem(409, "character.operation-conflict"); }
        catch (CharacterCapabilityEditConflictException exception) { return Problem(409, exception.Code); }
        catch (ArgumentException) { return Invalid(); }
    }
}

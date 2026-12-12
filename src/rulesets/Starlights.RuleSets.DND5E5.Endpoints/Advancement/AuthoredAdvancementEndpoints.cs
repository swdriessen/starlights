using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>Owner-scoped authored advancement routes using the shared operation coordinator.</summary>
public static class AuthoredAdvancementEndpoints
{
    private const string _kind = "dnd-authored-advancement-level-edit:v1";

    /// <summary>Maps the authenticated authored advancement operations.</summary>
    public static void MapAuthoredAdvancement(this WebApplication app)
    {
        if (!((IApplicationBuilder)app).Properties.TryAdd(typeof(AuthoredAdvancementEndpoints).FullName + ".Endpoints", true))
        {
            throw new InvalidOperationException("DND authored advancement endpoints are already mapped.");
        }

        var group = app.MapGroup("/api/characters/{characterId:guid}/authored-advancement")
            .RequireAuthorization().WithTags("DND authored advancement");
        group.MapGet("/build", ReadBuild)
            .WithName("GetDndAuthoredAdvancementBuild").Produces<AuthoredBuildResponse>()
            .Produces(401).Produces(404).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapGet("/options", ReadOptions)
            .WithMetadata(new AuthoredOptionsMetadata())
            .WithName("GetDndAuthoredAdvancementOptions").Produces<AuthoredOptionsResponse>()
            .Produces<CharacterConflictProblem>(400, contentType: "application/problem+json").Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/gains", Edit)
            .WithName("EditDndAuthoredAdvancementGains").Accepts<AuthoredLevelRequest>("application/json")
            .Produces<AuthoredOperationResponse>().Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/gains/preview", Preview)
            .WithName("PreviewDndAuthoredAdvancementGains").Accepts<AuthoredLevelRequest>("application/json")
            .Produces<AuthoredOperationResponse>().Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/gains/corrections", Correct)
            .WithName("CorrectDndAuthoredAdvancementGain").Accepts<AuthoredGainCorrectionRequest>("application/json")
            .Produces<AuthoredOperationResponse>().Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/gains/corrections/preview", PreviewCorrection)
            .WithName("PreviewDndAuthoredAdvancementGainCorrection").Accepts<AuthoredGainCorrectionRequest>("application/json")
            .Produces<AuthoredOperationResponse>().Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/operations/{operationId:guid}/confirm", Confirm)
            .WithName("ConfirmDndAuthoredAdvancement").Accepts<AuthoredPreviewLifecycleRequest>("application/json")
            .Produces<AuthoredOperationResponse>().Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/operations/{operationId:guid}/cancel", Cancel)
            .WithName("CancelDndAuthoredAdvancement").Accepts<AuthoredPreviewLifecycleRequest>("application/json")
            .Produces<AuthoredOperationResponse>().Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404).Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }

    private static async Task<IResult> ReadBuild(Guid characterId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, DndAuthoredCapabilityDiscovery discovery,
        ICharacterBuildPolicyResolver policies, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null) { return Results.NotFound(); }
        var provider = discovery.Resolve(state);
        return provider is null ? Unsupported() : Results.Ok(Project(state, provider, policies));
    }

    private static async Task<IResult> ReadOptions(Guid characterId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, DndAuthoredCapabilityDiscovery discovery,
        [FromQuery] string? entryId, [FromQuery] string? targetLevel,
        [FromQuery] string? expectedRevision,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null) { return Results.NotFound(); }
        var provider = discovery.Resolve(state);
        if (provider is null) { return Unsupported(); }
        if (http.Request.Query.Count != 3 || http.Request.Query.Any(pair => pair.Value.Count != 1)
            || !Guid.TryParse(entryId, out var entryGuid) || entryGuid == Guid.Empty
            || !int.TryParse(targetLevel, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var target)
            || !long.TryParse(expectedRevision, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var revision) || revision < 0)
        {
            return Invalid();
        }
        if (state.Revision != revision) { return Problem(409, "character.stale-revision"); }
        try
        {
            return Results.Ok(new AuthoredOptionsResponse(state.Revision, provider.Content,
                provider.ReadLevelOptions(state.Character.Build!.Composition, entryGuid, target)));
        }
        catch (AuthoredEntryUnavailableException) { return Problem(409, "character.entry-unavailable"); }
        catch (ArgumentException) { return Invalid(); }
    }

    internal sealed class AuthoredOptionsMetadata;

    private static async Task<IResult> Edit(Guid characterId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
        DndAuthoredCapabilityDiscovery discovery, ICharacterBuildPolicyResolver policies,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null) { return Results.NotFound(); }
        var provider = discovery.Resolve(state);
        if (provider is null) { return Unsupported(); }
        var request = await Read<AuthoredLevelRequest>(http, cancellationToken);
        if (!Valid(request) || request!.NewGains.Any(gain => gain.Method == "application-roll" || gain.RawInput is null))
        {
            return Invalid();
        }
        try
        {
            var intent = request.Intent();
            var command = new AuthoredLevelCommand(request.EntryId, request.TargetLevel,
                request.NewGains.Select(gain => new AuthoredGainIntent(
                    gain.AttainedLevel, gain.Method, gain.RawInput!.Value)).ToArray());
            var result = await edits.EditLogicalOperationAsync(characterId, request, _kind, intent,
                command, cancellationToken);
            return result is null ? Results.NotFound() : Results.Ok(new AuthoredOperationResponse(
                request.OperationId, "accepted", request.ExpectedRevision, result.AcceptedRevision,
                Project(result.State, provider, policies), []));
        }
        catch (AuthoredEntryUnavailableException) { return Problem(409, "character.entry-unavailable"); }
        catch (CharacterOperationConflictException) { return Problem(409, "character.operation-conflict"); }
        catch (CharacterCapabilityEditConflictException exception) { return Problem(409, exception.Code); }
        catch (ArgumentException) { return Invalid(); }
    }

    private static async Task<IResult> Preview(Guid characterId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
        DndAuthoredCapabilityDiscovery discovery, ICharacterBuildPolicyResolver policies,
        IHitPointDieRoller roller, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        var state = await snapshots.ReadAsync(characterId, cancellationToken);
        if (state is null) { return Results.NotFound(); }
        var provider = discovery.Resolve(state);
        if (provider is null) { return Unsupported(); }
        var request = await Read<AuthoredLevelRequest>(http, cancellationToken);
        if (!Valid(request) || !request!.NewGains.Any(gain => gain.Method == "application-roll"))
        {
            return Invalid();
        }
        try
        {
            var intent = request.Intent();
            var operation = new CharacterEditOperationRequest(request.OperationId, _kind, request.ExpectedContent,
                request.ExpectedRevision, CharacterOperationFingerprint.Create(characterId, _kind,
                    request.ExpectedContent, request.ExpectedRevision, intent));
            var result = await edits.PreparePreviewAsync(characterId, operation, (current, _) =>
            {
                var context = CharacterCompositionValidationContext.Persisted(characterId,
                    current.Character.OwnerId, provider.RulesetId, provider.Content,
                    current.Revision, provider.ExpectedRawPackSha256);
                return Task.FromResult(provider.PrepareLevelPreview(current.Character.Build!.Composition,
                    context, intent, roller).Serialize());
            }, cancellationToken);
            return result is null ? Results.NotFound()
                : Results.Ok(ProjectOperation(characterId, result, request.ExpectedContent, request.ExpectedRevision,
                    provider, policies));
        }
        catch (AuthoredEntryUnavailableException) { return Problem(409, "character.entry-unavailable"); }
        catch (CharacterOperationConflictException) { return Problem(409, "character.operation-conflict"); }
        catch (CharacterCapabilityEditConflictException exception) { return Problem(409, exception.Code); }
        catch (ArgumentException) { return Invalid(); }
    }

    private static Task<IResult> Confirm(Guid characterId, Guid operationId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
        DndAuthoredCapabilityDiscovery discovery, ICharacterBuildPolicyResolver policies,
        ICharacterBuildSnapshotProjector projector, CancellationToken cancellationToken)
    {
        return Lifecycle(characterId, operationId, http, snapshots, edits, discovery, policies, projector,
            true, cancellationToken);
    }

    private static Task<IResult> Cancel(Guid characterId, Guid operationId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
        DndAuthoredCapabilityDiscovery discovery, ICharacterBuildPolicyResolver policies,
        ICharacterBuildSnapshotProjector projector, CancellationToken cancellationToken)
    {
        return Lifecycle(characterId, operationId, http, snapshots, edits, discovery, policies, projector,
            false, cancellationToken);
    }

    private static async Task<IResult> Lifecycle(Guid characterId, Guid operationId, HttpContext http,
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
                ? AuthoredAdvancementCapabilityProvider.CorrectionOperationKind : _kind;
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

    private static AuthoredOperationResponse ProjectOperation(Guid characterId, CharacterCapabilityOperationResult result,
        CharacterContentBinding content, long revision, AuthoredAdvancementCapabilityProvider provider,
        ICharacterBuildPolicyResolver policies)
    {
        var correction = IsCorrectionOperation(result.Operation);
        var operationKind = correction
            ? AuthoredAdvancementCapabilityProvider.CorrectionOperationKind : _kind;
        var payloadFingerprint = correction
            ? CorrectionPayload(result.Operation).FingerprintIntent()
            : Payload(result.Operation).FingerprintIntent();
        var payloadValid = correction
            ? ValidCorrectionLifecycle(CorrectionPayload(result.Operation), characterId,
                result.State.Character.OwnerId, content, revision, provider)
            : ValidLevelLifecycle(Payload(result.Operation), characterId, result.State.Character.OwnerId,
                content, revision, provider);
        if (!payloadValid || result.Operation.Fingerprint != CharacterOperationFingerprint.Create(
                characterId, operationKind, content, revision, payloadFingerprint))
        {
            throw new InvalidCharacterStateException("The saved authored operation payload is invalid.");
        }
        var previewGains = correction
            ? [CorrectionPreviewGain(CorrectionPayload(result.Operation))]
            : Payload(result.Operation).Gains;
        var lifecycle = result.Operation switch
        {
            CharacterPreviewOperation { LifecycleState: CharacterEditOperationLifecycle.PreviewReady } => "preview-ready",
            CharacterPreviewOperation { LifecycleState: CharacterEditOperationLifecycle.PreviewStale } => "preview-stale",
            CharacterPreviewOperation { LifecycleState: CharacterEditOperationLifecycle.PreviewCancelled } => "preview-cancelled",
            CharacterAcceptedOperationReceipt => "accepted",
            _ => throw new CharacterOperationConflictException()
        };
        return new(result.Operation.OperationId, lifecycle, revision,
            (result.Operation as CharacterAcceptedOperationReceipt)?.AcceptedRevision,
            Project(result.State, provider, policies), previewGains);
    }

    private static AuthoredHitPointPreviewPayload Payload(CharacterOperationResult operation)
    {
        var raw = operation switch
        {
            CharacterPreviewOperation preview when preview.OperationKind == _kind => preview.CapabilityPayload,
            CharacterAcceptedOperationReceipt accepted when accepted.OperationKind == _kind => accepted.CapabilityPayload,
            _ => throw new CharacterOperationConflictException()
        };
        try { return AuthoredHitPointPreviewPayload.Deserialize(raw!); }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            throw new InvalidCharacterStateException("The saved authored operation payload is invalid.");
        }
    }

    private static bool IsCorrectionOperation(CharacterOperationResult operation)
    {
        return operation switch
        {
            CharacterPreviewOperation preview =>
                preview.OperationKind == AuthoredAdvancementCapabilityProvider.CorrectionOperationKind,
            CharacterAcceptedOperationReceipt accepted =>
                accepted.OperationKind == AuthoredAdvancementCapabilityProvider.CorrectionOperationKind,
            _ => false
        };
    }

    private static AuthoredGainCorrectionPayload CorrectionPayload(CharacterOperationResult operation)
    {
        var raw = operation switch
        {
            CharacterPreviewOperation preview when preview.OperationKind
                == AuthoredAdvancementCapabilityProvider.CorrectionOperationKind => preview.CapabilityPayload,
            CharacterAcceptedOperationReceipt accepted when accepted.OperationKind
                == AuthoredAdvancementCapabilityProvider.CorrectionOperationKind => accepted.CapabilityPayload,
            _ => throw new CharacterOperationConflictException()
        };
        try { return AuthoredGainCorrectionPayload.Deserialize(raw!); }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            throw new InvalidCharacterStateException("The saved authored correction payload is invalid.");
        }
    }

    private static bool ValidLevelLifecycle(AuthoredHitPointPreviewPayload payload, Guid characterId,
        Guid ownerId, CharacterContentBinding content, long revision,
        AuthoredAdvancementCapabilityProvider provider)
    {
        return payload.OperationId != Guid.Empty && payload.CharacterId == characterId
            && payload.OwnerId == ownerId && payload.Content == content && payload.ExpectedRevision == revision
            && payload.RawPackSha256 == provider.ExpectedRawPackSha256
            && payload.OperationId != Guid.Empty;
    }

    private static bool ValidCorrectionLifecycle(AuthoredGainCorrectionPayload payload, Guid characterId,
        Guid ownerId, CharacterContentBinding content, long revision,
        AuthoredAdvancementCapabilityProvider provider)
    {
        return payload.Version is 1 or 2 && payload.OperationId != Guid.Empty
            && payload.CharacterId == characterId && payload.OwnerId == ownerId
            && payload.Content == content && payload.ExpectedRevision == revision
            && payload.RawPackSha256 == provider.ExpectedRawPackSha256
            && payload.OriginalIntent is not null
            && payload.OriginalIntent.OperationId == payload.OperationId
            && payload.OriginalIntent.ExpectedRevision == revision
            && payload.OriginalIntent.ExpectedContent == content;
    }

    private static AuthoredHitPointPreviewPayload.GainItem CorrectionPreviewGain(
        AuthoredGainCorrectionPayload payload)
    {
        return new(payload.Before.GainId, payload.AttainedLevel, payload.ResolvedMethod,
            payload.ResolvedRawInput);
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

    private static Task<IResult> Correct(Guid characterId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
        DndAuthoredCapabilityDiscovery discovery, ICharacterBuildPolicyResolver policies,
        ICharacterBuildSnapshotProjector projector, IHitPointDieRoller roller,
        CancellationToken cancellationToken)
    {
        return SubmitCorrection(characterId, http, snapshots, edits, discovery, policies, projector,
            roller, preview: false, cancellationToken);
    }

    private static Task<IResult> PreviewCorrection(Guid characterId, HttpContext http,
        ICharacterOwnedSnapshotReader snapshots, ICharacterCapabilityEditCoordinator edits,
        DndAuthoredCapabilityDiscovery discovery, ICharacterBuildPolicyResolver policies,
        ICharacterBuildSnapshotProjector projector, IHitPointDieRoller roller,
        CancellationToken cancellationToken)
    {
        return SubmitCorrection(characterId, http, snapshots, edits, discovery, policies, projector,
            roller, preview: true, cancellationToken);
    }

    private static async Task<IResult> SubmitCorrection(Guid characterId, HttpContext http,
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

    private static AuthoredBuildResponse Project(CharacterEditState state, AuthoredAdvancementCapabilityProvider provider,
        ICharacterBuildPolicyResolver policies)
    {
        var build = state.Character.Build!;
        var rules = (BuildRules)policies.ValidatePinnedState(build.RulesetId, build.Content, build.Composition);
        var facts = BuildRules.Facts(build.Composition).AuthoredAdvancement!;
        var entry = facts.Entries.SingleOrDefault(value => value.Active);
        var options = entry is null ? null : provider.ReadLevelOptions(build.Composition, entry.EntryId, entry.Level);
        var view = rules.View(build.Composition);
        var statistic = options is null ? null : view.Statistics.SingleOrDefault(value => value.Id == options.Target);
        var issues = view.ReadinessIssues.Concat(statistic?.CalculationIssues ?? []).Distinct().ToArray();
        return new(state.Revision, build.Content, facts.Entries, facts.Gains, options,
            statistic?.Value, issues);
    }

    private static bool Valid(AuthoredLevelRequest? request)
    {
        return request is not null && request.OperationId != Guid.Empty && request.ExpectedContent is not null
            && request.ExpectedRevision >= 0 && request.ExpectedRevision < long.MaxValue
            && request.EntryId != Guid.Empty && request.TargetLevel is >= 1 and <= 20
            && request.NewGains is not null && request.NewGains.Count <= 19
            && request.NewGains.All(gain => gain is not null && gain.AttainedLevel is >= 2 and <= 20
                && gain.Method is "fixed" or "physical-roll" or "application-roll");
    }

    private static bool ValidCorrection(AuthoredGainCorrectionRequest? request)
    {
        return request is not null && request.OperationId != Guid.Empty
            && request.ExpectedContent is not null && request.ExpectedRevision >= 0
            && request.ExpectedRevision < long.MaxValue && request.GainId != Guid.Empty
            && request.Method is "fixed" or "physical-roll" or "application-roll";
    }

    private static async Task<T?> Read<T>(HttpContext http, CancellationToken cancellationToken) where T : class
    {
        if (!http.Request.HasJsonContentType()) { return null; }
        using var buffer = new MemoryStream();
        await http.Request.Body.CopyToAsync(buffer, cancellationToken);
        return AuthoredRequestParser.TryParse<T>(buffer.ToArray(), out var request) ? request : null;
    }

    private static IResult Invalid()
    {
        return Problem(400, "character.invalid-hit-point-gains");
    }

    private static IResult Unsupported()
    {
        return Problem(409, "character.capability-unsupported");
    }

    private static IResult Problem(int status, string code)
    {
        return Results.Json(
            new CharacterConflictProblem($"urn:starlights:{code.Replace('.', ':')}", "Character advancement request failed", status,
                "The requested Character advancement operation could not be completed.", code),
            statusCode: status, contentType: "application/problem+json");
    }
}

/// <summary>A revision-qualified authored level intent.</summary>
public sealed record AuthoredLevelRequest(
    [property: JsonRequired] Guid OperationId, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] CharacterContentBinding ExpectedContent, [property: JsonRequired] Guid EntryId,
    [property: JsonRequired] int TargetLevel,
    [property: JsonRequired] IReadOnlyList<AuthoredHitPointPreviewPayload.GainIntent> NewGains)
    : ICharacterCapabilityEditRequest
{
    internal AuthoredHitPointPreviewPayload.RequestIntent Intent()
    {
        return new(OperationId, ExpectedRevision, ExpectedContent, EntryId, TargetLevel, NewGains);
    }
}

/// <summary>A revision-qualified request to replace one accepted authored gain.</summary>
public sealed record AuthoredGainCorrectionRequest(
    [property: JsonRequired] Guid OperationId, [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] CharacterContentBinding ExpectedContent, [property: JsonRequired] Guid GainId,
    [property: JsonRequired] string Method, [property: JsonRequired] int? RawInput)
    : ICharacterCapabilityEditRequest
{
    internal AuthoredGainCorrectionPayload.RequestIntent Intent()
    {
        return new(OperationId, ExpectedRevision, ExpectedContent, GainId, Method, RawInput);
    }
}

/// <summary>The saved authored advancement and current calculation evidence.</summary>
public sealed record AuthoredBuildResponse(long Revision, CharacterContentBinding Content,
    IReadOnlyList<AuthoredClassEntry> Entries, IReadOnlyList<AuthoredHitPointGain> Gains,
    AuthoredLevelOptions? Options, int? HitPoints, IReadOnlyList<EligibilityReason> Issues);

/// <summary>Revision-qualified authored level options.</summary>
public sealed record AuthoredOptionsResponse(long Revision, CharacterContentBinding Content, AuthoredLevelOptions Options);

/// <summary>The durable lifecycle result and current authored build.</summary>
public sealed record AuthoredOperationResponse(Guid OperationId, string Lifecycle, long ExpectedRevision,
    long? AcceptedRevision, AuthoredBuildResponse Build, IReadOnlyList<AuthoredHitPointPreviewPayload.GainItem> PreviewGains);

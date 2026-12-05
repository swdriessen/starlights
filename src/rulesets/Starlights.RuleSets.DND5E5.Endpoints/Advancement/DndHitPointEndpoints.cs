using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>Maps authenticated DND HP gain edits, previews, confirmation, cancellation and corrections.</summary>
internal static class DndHitPointEndpoints
{
    private const string _levelOperationKind = "dnd-advancement-level-edit";
    private const string _correctionOperationKind = "dnd-hp-gain-correction";
    private const string _levelIntentKind = "level-edit";
    private const string _correctionIntentKind = "gain-correction";

    private static readonly JsonSerializerOptions _payloadJson = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        NumberHandling = JsonNumberHandling.Strict
    };

    internal static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/characters/{characterId:guid}/advancement")
            .RequireAuthorization().WithTags("DND advancement");
        group.MapPost("/gains", EditGainsAsync)
            .WithName("EditDndFighterHitPointGains")
            .WithSummary("Accept fixed and reported physical Fighter Hit Point gains directly.")
            .Accepts<FighterHitPointLevelEditRequest>("application/json")
            .Produces<DndHitPointOperationResponse>()
            .Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/gains/preview", PrepareGainsAsync)
            .WithName("PrepareDndFighterHitPointGains")
            .WithSummary("Save a complete proposed Fighter level gain including application-generated rolls.")
            .Accepts<FighterHitPointLevelEditRequest>("application/json")
            .Produces<DndHitPointOperationResponse>()
            .Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/gains/corrections", CorrectGainAsync)
            .WithName("CorrectDndFighterHitPointGain")
            .WithSummary("Accept a fixed or reported physical correction for one saved Fighter gain.")
            .Accepts<FighterGainCorrectionRequest>("application/json")
            .Produces<DndHitPointOperationResponse>()
            .Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/gains/corrections/preview", PrepareCorrectionAsync)
            .WithName("PrepareDndFighterHitPointGainCorrection")
            .WithSummary("Save an application-generated roll for an explicit Fighter gain correction.")
            .Accepts<FighterGainCorrectionRequest>("application/json")
            .Produces<DndHitPointOperationResponse>()
            .Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/operations/{operationId:guid}/confirm", ConfirmAsync)
            .WithName("ConfirmDndFighterHitPointOperation")
            .WithSummary("Confirm only the saved DND Hit Point preview.")
            .Accepts<FighterPreviewLifecycleRequest>("application/json")
            .Produces<DndHitPointOperationResponse>()
            .Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
        group.MapPost("/operations/{operationId:guid}/cancel", CancelAsync)
            .WithName("CancelDndFighterHitPointOperation")
            .WithSummary("Cancel a saved DND Hit Point preview without changing Character facts.")
            .Accepts<FighterPreviewLifecycleRequest>("application/json")
            .Produces<DndHitPointOperationResponse>()
            .Produces<CharacterConflictProblem>(400, contentType: "application/problem+json")
            .Produces(401).Produces(404)
            .Produces<CharacterConflictProblem>(409, contentType: "application/problem+json");
    }

    private static async Task<IResult> EditGainsAsync(
        Guid characterId,
        HttpContext context,
        ICharacterOwnedSnapshotReader snapshots,
        ICharacterCapabilityEditCoordinator edits,
        CharacterContentCatalog catalog,
        ICharacterBuildPolicyResolver policies,
        IPersistedCompositionContentValidatorResolver validators,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var owned = await snapshots.ReadAsync(characterId, cancellationToken);
        if (owned is null)
        {
            return Results.NotFound();
        }

        var request = await ReadRequestAsync<FighterHitPointLevelEditRequest>(context, cancellationToken);
        if (request is null || request.HasApplicationRoll
            || !request.TryCreateCommand(allowApplicationRoll: false, out var command)
            || command is null)
        {
            return Invalid("character.invalid-hit-point-gains", "The Hit Point gain input is invalid.");
        }

        try
        {
            _ = DndF05BuildEndpoints.Project(owned, catalog, policies, validators);
            var result = await edits.EditLogicalOperationAsync(
                characterId, request, _levelOperationKind, request, command, cancellationToken);
            if (result is null)
            {
                return Results.NotFound();
            }

            var operation = await edits.FindOperationAsync(
                characterId, request.OperationId, cancellationToken);
            if (operation is not CharacterAcceptedOperationReceipt accepted
                || accepted.OperationKind != _levelOperationKind)
            {
                return Conflict("character.operation-conflict",
                    "The operation identity is reserved for a different lifecycle.");
            }

            var build = DndF05BuildEndpoints.Project(
                result.State, catalog, policies, validators, result.AcceptedRevision);
            var gains = request.NewGains.Select(gain =>
            {
                var saved = build.Advancement.Gains.SingleOrDefault(item =>
                    item.EntryId == request.EntryId && item.ClassLevel == gain.ClassLevel);
                return new DndHitPointGainResponse(
                    gain.ClassLevel,
                    WireMethod(gain.Method),
                    saved?.RawInput ?? gain.RawInput,
                    saved?.GainId,
                    saved?.AcceptedBase);
            }).ToArray();
            return Results.Ok(new DndHitPointOperationResponse(
                accepted.OperationId,
                DndHitPointOperationState.Accepted,
                accepted.ExpectedRevision,
                accepted.AcceptedRevision,
                accepted.Status,
                build,
                Array.AsReadOnly(gains)));
        }
        catch (FighterLevelEditException exception)
        {
            return exception.Kind == FighterLevelEditException.FailureKind.EntryUnavailable
                ? Conflict("character.entry-unavailable", "The requested Fighter entry is unavailable.")
                : Invalid("character.invalid-hit-point-gains", "The Hit Point gain input is invalid.");
        }
        catch (ArgumentException)
        {
            return Invalid("character.invalid-hit-point-gains", "The Hit Point gain input is invalid.");
        }
        catch (CharacterOperationConflictException)
        {
            return Conflict("character.operation-conflict",
                "The operation identity is reserved for a different request or lifecycle.");
        }
        catch (CharacterCapabilityEditConflictException exception)
        {
            return Conflict(exception.Code, "Reload the current Character before reviewing this operation.");
        }
    }

    private static async Task<IResult> PrepareGainsAsync(
        Guid characterId,
        HttpContext context,
        ICharacterOwnedSnapshotReader snapshots,
        ICharacterCapabilityEditCoordinator edits,
        CharacterContentCatalog catalog,
        ICharacterBuildPolicyResolver policies,
        IPersistedCompositionContentValidatorResolver validators,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var owned = await snapshots.ReadAsync(characterId, cancellationToken);
        if (owned is null)
        {
            return Results.NotFound();
        }

        var request = await ReadRequestAsync<FighterHitPointLevelEditRequest>(context, cancellationToken);
        if (request is null || !request.HasApplicationRoll
            || !request.TryCreateCommand(allowApplicationRoll: true, out _))
        {
            return Invalid("character.invalid-hit-point-gains", "The Hit Point gain input is invalid.");
        }

        try
        {
            _ = DndF05BuildEndpoints.Project(owned, catalog, policies, validators);
            var operation = CreateOperation(characterId, request, _levelOperationKind, request);
            var result = await edits.PreparePreviewAsync(
                characterId,
                operation,
                (state, _) => Task.FromResult(Serialize(PrepareLevelPayload(state, request, catalog, policies, validators))),
                cancellationToken);
            if (result is null)
            {
                return Results.NotFound();
            }

            var payload = ReadPayload(result.Operation);
            if (payload is null || payload.OperationId != request.OperationId
                || payload.OperationKind != _levelOperationKind || payload.IntentKind != _levelIntentKind
                || payload.ExpectedRevision != request.ExpectedRevision
                || payload.ExpectedContent != request.ExpectedContent
                || result.Operation is CharacterLegacyOperationReceipt)
            {
                return Conflict("character.operation-conflict",
                    "The operation identity is reserved for a different request or lifecycle.");
            }

            return Results.Ok(ProjectOperation(
                result, payload, catalog, policies, validators));
        }
        catch (FighterLevelEditException exception)
        {
            return exception.Kind == FighterLevelEditException.FailureKind.EntryUnavailable
                ? Conflict("character.entry-unavailable", "The requested Fighter entry is unavailable.")
                : Invalid("character.invalid-hit-point-gains", "The Hit Point gain input is invalid.");
        }
        catch (CharacterOperationConflictException)
        {
            return Conflict("character.operation-conflict",
                "The operation identity is reserved for a different request or lifecycle.");
        }
        catch (CharacterCapabilityEditConflictException exception)
        {
            return Conflict(exception.Code, "Reload the current Character before reviewing this operation.");
        }
        catch (ArgumentException)
        {
            return Invalid("character.invalid-hit-point-gains", "The Hit Point gain input is invalid.");
        }
    }

    private static async Task<IResult> CorrectGainAsync(
        Guid characterId,
        HttpContext context,
        ICharacterOwnedSnapshotReader snapshots,
        ICharacterCapabilityEditCoordinator edits,
        CharacterContentCatalog catalog,
        ICharacterBuildPolicyResolver policies,
        IPersistedCompositionContentValidatorResolver validators,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var owned = await snapshots.ReadAsync(characterId, cancellationToken);
        if (owned is null)
        {
            return Results.NotFound();
        }

        var request = await ReadRequestAsync<FighterGainCorrectionRequest>(context, cancellationToken);
        if (request is null
            || !request.TryCreateCommand(allowApplicationRoll: false, out var command)
            || command is null)
        {
            return Invalid("character.invalid-hit-point-correction", "The Hit Point correction input is invalid.");
        }

        try
        {
            _ = DndF05BuildEndpoints.Project(owned, catalog, policies, validators);
            var result = await edits.EditLogicalOperationAsync(
                characterId, request, _correctionOperationKind, request, command, cancellationToken);
            if (result is null)
            {
                return Results.NotFound();
            }

            var operation = await edits.FindOperationAsync(
                characterId, request.OperationId, cancellationToken);
            if (operation is not CharacterAcceptedOperationReceipt accepted
                || accepted.OperationKind != _correctionOperationKind)
            {
                return Conflict("character.operation-conflict",
                    "The operation identity is reserved for a different request or lifecycle.");
            }

            var build = DndF05BuildEndpoints.Project(
                result.State, catalog, policies, validators, result.AcceptedRevision);
            var gain = build.Advancement.Gains.SingleOrDefault(item => item.GainId == request.GainId);
            if (gain is null)
            {
                return Conflict("character.gain-unavailable", "The corrected Hit Point gain is unavailable.");
            }

            return Results.Ok(new DndHitPointOperationResponse(
                accepted.OperationId,
                DndHitPointOperationState.Accepted,
                accepted.ExpectedRevision,
                accepted.AcceptedRevision,
                accepted.Status,
                build,
                [new(gain.ClassLevel, WireMethod(request.Method), gain.RawInput, gain.GainId, gain.AcceptedBase)]));
        }
        catch (FighterHitPointGainCorrectionException exception)
        {
            return exception.Kind switch
            {
                FighterHitPointGainCorrectionException.FailureKind.GainUnavailable =>
                    Conflict("character.gain-unavailable", "The corrected Hit Point gain is unavailable."),
                FighterHitPointGainCorrectionException.FailureKind.OperationIdentityConflict =>
                    Conflict("character.operation-conflict", "The operation identity is already reserved."),
                _ => Invalid("character.invalid-hit-point-correction", "The Hit Point correction input is invalid.")
            };
        }
        catch (ArgumentException)
        {
            return Invalid("character.invalid-hit-point-correction", "The Hit Point correction input is invalid.");
        }
        catch (CharacterOperationConflictException)
        {
            return Conflict("character.operation-conflict",
                "The operation identity is reserved for a different request or lifecycle.");
        }
        catch (CharacterCapabilityEditConflictException exception)
        {
            return Conflict(exception.Code, "Reload the current Character before reviewing this operation.");
        }
    }

    private static async Task<IResult> PrepareCorrectionAsync(
        Guid characterId,
        HttpContext context,
        ICharacterOwnedSnapshotReader snapshots,
        ICharacterCapabilityEditCoordinator edits,
        CharacterContentCatalog catalog,
        ICharacterBuildPolicyResolver policies,
        IPersistedCompositionContentValidatorResolver validators,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var owned = await snapshots.ReadAsync(characterId, cancellationToken);
        if (owned is null)
        {
            return Results.NotFound();
        }

        var request = await ReadRequestAsync<FighterGainCorrectionRequest>(context, cancellationToken);
        if (request is null
            || request.Method != FighterHitPointGainMethod.ApplicationRoll
            || !request.TryCreateCommand(allowApplicationRoll: true, out _))
        {
            return Invalid("character.invalid-hit-point-correction", "The Hit Point correction input is invalid.");
        }

        try
        {
            _ = DndF05BuildEndpoints.Project(owned, catalog, policies, validators);
            var operation = CreateOperation(characterId, request, _correctionOperationKind, request);
            var result = await edits.PreparePreviewAsync(
                characterId,
                operation,
                (state, _) => Task.FromResult(Serialize(PrepareCorrectionPayload(
                    state, request, catalog, policies, validators))),
                cancellationToken);
            if (result is null)
            {
                return Results.NotFound();
            }

            var payload = ReadPayload(result.Operation);
            if (payload is null || payload.OperationId != request.OperationId
                || payload.OperationKind != _correctionOperationKind
                || payload.IntentKind != _correctionIntentKind
                || payload.ExpectedRevision != request.ExpectedRevision
                || payload.ExpectedContent != request.ExpectedContent
                || payload.GainId != request.GainId
                || result.Operation is CharacterLegacyOperationReceipt)
            {
                return Conflict("character.operation-conflict",
                    "The operation identity is reserved for a different request or lifecycle.");
            }

            return Results.Ok(ProjectOperation(
                result, payload, catalog, policies, validators));
        }
        catch (FighterHitPointGainCorrectionException exception)
        {
            return exception.Kind switch
            {
                FighterHitPointGainCorrectionException.FailureKind.GainUnavailable =>
                    Conflict("character.gain-unavailable", "The corrected Hit Point gain is unavailable."),
                FighterHitPointGainCorrectionException.FailureKind.OperationIdentityConflict =>
                    Conflict("character.operation-conflict", "The operation identity is already reserved."),
                _ => Invalid("character.invalid-hit-point-correction", "The Hit Point correction input is invalid.")
            };
        }
        catch (CharacterOperationConflictException)
        {
            return Conflict("character.operation-conflict",
                "The operation identity is reserved for a different request or lifecycle.");
        }
        catch (CharacterCapabilityEditConflictException exception)
        {
            return Conflict(exception.Code, "Reload the current Character before reviewing this operation.");
        }
        catch (ArgumentException)
        {
            return Invalid("character.invalid-hit-point-correction", "The Hit Point correction input is invalid.");
        }
    }

    private static async Task<IResult> ConfirmAsync(
        Guid characterId,
        Guid operationId,
        HttpContext context,
        ICharacterCapabilityEditCoordinator edits,
        ICharacterOwnedSnapshotReader snapshots,
        CharacterContentCatalog catalog,
        ICharacterBuildPolicyResolver policies,
        IPersistedCompositionContentValidatorResolver validators,
        ICharacterBuildSnapshotProjector projector,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (await snapshots.ReadAsync(characterId, cancellationToken) is null)
        {
            return Results.NotFound();
        }

        var request = await ReadRequestAsync<FighterPreviewLifecycleRequest>(context, cancellationToken);
        if (operationId == Guid.Empty
            || request is null
            || request.ExpectedRevision < 0 || request.ExpectedRevision == long.MaxValue)
        {
            return Invalid("character.invalid-operation", "The preview confirmation input is invalid.");
        }

        try
        {
            var prior = await edits.FindOperationAsync(characterId, operationId, cancellationToken);
            if (prior is null)
            {
                return Results.NotFound();
            }

            var payload = ReadPayload(prior);
            if (!MatchesLifecycleRequest(prior, payload, operationId, request))
            {
                return Conflict("character.operation-conflict",
                    "The operation identity or expected binding does not match the saved preview.");
            }

            var operation = new CharacterEditOperationRequest(
                operationId,
                OperationKind(prior),
                request.ExpectedContent,
                request.ExpectedRevision,
                prior.Fingerprint);
            var result = await edits.ConfirmPreviewAsync(
                characterId,
                operation,
                (character, savedPayload, acceptance, _) => ApplySavedPayloadAsync(
                    character, savedPayload, acceptance, catalog, policies, validators, projector),
                cancellationToken);
            if (result is null)
            {
                return Results.NotFound();
            }

            return Results.Ok(ProjectOperation(result, payload!, catalog, policies, validators));
        }
        catch (CharacterOperationConflictException)
        {
            return Conflict("character.operation-conflict",
                "The operation identity is reserved for a different request or lifecycle.");
        }
        catch (CharacterCapabilityEditConflictException exception)
        {
            return Conflict(exception.Code, "Reload the current Character before reviewing this operation.");
        }
    }

    private static async Task<IResult> CancelAsync(
        Guid characterId,
        Guid operationId,
        HttpContext context,
        ICharacterCapabilityEditCoordinator edits,
        ICharacterOwnedSnapshotReader snapshots,
        CharacterContentCatalog catalog,
        ICharacterBuildPolicyResolver policies,
        IPersistedCompositionContentValidatorResolver validators,
        CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (await snapshots.ReadAsync(characterId, cancellationToken) is null)
        {
            return Results.NotFound();
        }

        var request = await ReadRequestAsync<FighterPreviewLifecycleRequest>(context, cancellationToken);
        if (operationId == Guid.Empty
            || request is null
            || request.ExpectedRevision < 0 || request.ExpectedRevision == long.MaxValue)
        {
            return Invalid("character.invalid-operation", "The preview cancellation input is invalid.");
        }

        try
        {
            var prior = await edits.FindOperationAsync(characterId, operationId, cancellationToken);
            if (prior is null)
            {
                return Results.NotFound();
            }

            var payload = ReadPayload(prior);
            if (!MatchesLifecycleRequest(prior, payload, operationId, request))
            {
                return Conflict("character.operation-conflict",
                    "The operation identity or expected binding does not match the saved preview.");
            }

            var operation = new CharacterEditOperationRequest(
                operationId,
                OperationKind(prior),
                request.ExpectedContent,
                request.ExpectedRevision,
                prior.Fingerprint);
            var result = await edits.CancelPreviewAsync(characterId, operation, cancellationToken);
            if (result is null)
            {
                return Results.NotFound();
            }

            return Results.Ok(ProjectOperation(result, payload!, catalog, policies, validators));
        }
        catch (CharacterOperationConflictException)
        {
            return Conflict("character.operation-conflict",
                "The operation identity is reserved for a different request or lifecycle.");
        }
        catch (CharacterCapabilityEditConflictException exception)
        {
            return Conflict(exception.Code, "Reload the current Character before reviewing this operation.");
        }
    }

    private static DndHitPointOperationPayload PrepareLevelPayload(
        CharacterEditState state,
        FighterHitPointLevelEditRequest request,
        CharacterContentCatalog catalog,
        ICharacterBuildPolicyResolver policies,
        IPersistedCompositionContentValidatorResolver validators)
    {
        var provider = ResolveProvider(state, catalog, policies, validators);
        var options = provider.ReadFixedGainOptions(
            state.Character.Build!.Composition, request.EntryId, request.TargetClassLevel);
        if (options is null
            || !request.NewGains.Select(gain => gain.ClassLevel).SequenceEqual(
                options.RequiredNewGains.Select(gain => gain.ClassLevel)))
        {
            throw new FighterLevelEditException(FighterLevelEditException.FailureKind.InvalidInput);
        }

        foreach (var gain in request.NewGains)
        {
            if (gain.ClassLevel is < 2 or > 20
                || (gain.Method == FighterHitPointGainMethod.Fixed && gain.RawInput is not null)
                || (gain.Method == FighterHitPointGainMethod.ApplicationRoll && gain.RawInput is not null)
                || (gain.Method == FighterHitPointGainMethod.PhysicalRoll
                    && (gain.RawInput is null || gain.RawInput < 1
                        || gain.RawInput > provider.Advancement.HitPointDie)))
            {
                throw new FighterLevelEditException(FighterLevelEditException.FailureKind.InvalidInput);
            }
        }

        var payloadGains = request.NewGains.Select(gain =>
        {
            var rawInput = gain.Method switch
            {
                FighterHitPointGainMethod.ApplicationRoll =>
                    RandomNumberGenerator.GetInt32(1, provider.Advancement.HitPointDie + 1),
                FighterHitPointGainMethod.PhysicalRoll => gain.RawInput!.Value,
                FighterHitPointGainMethod.Fixed => (int?)null,
                _ => throw new FighterLevelEditException(FighterLevelEditException.FailureKind.InvalidInput)
            };
            return new DndHitPointOperationPayload.Gain(
                gain.ClassLevel, WireMethod(gain.Method), rawInput, null);
        }).ToArray();

        return new DndHitPointOperationPayload(
            1, _levelOperationKind, request.OperationId, request.ExpectedRevision,
            request.ExpectedContent, _levelIntentKind, request.EntryId, request.TargetClassLevel,
            null, Array.AsReadOnly(payloadGains));
    }

    private static DndHitPointOperationPayload PrepareCorrectionPayload(
        CharacterEditState state,
        FighterGainCorrectionRequest request,
        CharacterContentCatalog catalog,
        ICharacterBuildPolicyResolver policies,
        IPersistedCompositionContentValidatorResolver validators)
    {
        var provider = ResolveProvider(state, catalog, policies, validators);
        var preview = provider.GenerateApplicationGainCorrectionPreview(
            state.Character.Build!.Composition, request.OperationId, request.GainId);
        var gain = BuildRules.Facts(state.Character.Build.Composition).Advancement!.HitPointGains
            .SingleOrDefault(item => item.GainId == request.GainId.ToString("D"));
        if (gain is null)
        {
            throw new FighterHitPointGainCorrectionException(
                FighterHitPointGainCorrectionException.FailureKind.GainUnavailable);
        }

        return new DndHitPointOperationPayload(
            1, _correctionOperationKind, request.OperationId, request.ExpectedRevision,
            request.ExpectedContent, _correctionIntentKind, null, null, request.GainId,
            [new DndHitPointOperationPayload.Gain(
                gain.ClassLevel, WireMethod(request.Method), preview.RawInput, request.GainId)]);
    }

    private static async Task<Character> ApplySavedPayloadAsync(
        Character character,
        string savedPayload,
        EditAcceptanceCandidate acceptance,
        CharacterContentCatalog catalog,
        ICharacterBuildPolicyResolver policies,
        IPersistedCompositionContentValidatorResolver validators,
        ICharacterBuildSnapshotProjector projector)
    {
        var payload = DeserializePayload(savedPayload);
        var build = character.Build
            ?? throw new CharacterCapabilityEditConflictException("character.capability-unavailable");
        if (build.Content != payload.ExpectedContent
            || payload.ExpectedRevision != acceptance.ExpectedRevision
            || payload.OperationId != acceptance.OperationId)
        {
            throw new CharacterOperationConflictException();
        }

        var rules = policies.ValidatePinnedState(build.RulesetId, build.Content, build.Composition);
        var provider = ResolveProvider(character, catalog, policies, validators);
        var stage = projector.Summarize(rules, build.Composition).StageIds.FirstOrDefault()
            ?? throw new CharacterCapabilityEditConflictException("character.capability-unavailable");
        character.EnsureNavigation(stage, acceptance);
        switch (payload.IntentKind)
        {
            case _levelIntentKind when payload.OperationKind == _levelOperationKind
                && payload.EntryId is { } entryId && payload.TargetClassLevel is { } targetLevel:
                var gains = payload.Gains.Select(gain => new FighterAdvancementLifecycle.HitPointGainIntent(
                    gain.ClassLevel, ParseMethod(gain.Method), gain.RawInput)).ToArray();
                var levelCommand = new FighterGainEditCommand(entryId, targetLevel, Array.AsReadOnly(gains));
                if (provider is not ICharacterCompositionEdit<FighterGainEditCommand> levelEdit)
                {
                    throw new CharacterCapabilityEditConflictException("character.capability-unavailable");
                }

                character.ApplyCompositionEdit(rules, levelEdit, levelCommand, acceptance, provider);
                break;
            case _correctionIntentKind when payload.OperationKind == _correctionOperationKind
                && payload.GainId is { } gainId && payload.Gains.Count == 1
                && ParseMethod(payload.Gains[0].Method) == FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll
                && payload.Gains[0].RawInput is >= 1 and <= 10:
                var correctionCommand = new FighterHitPointGainCorrectionCommand(
                    payload.OperationId,
                    gainId,
                    FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll,
                    payload.Gains[0].RawInput);
                if (provider is not ICharacterCompositionEdit<FighterHitPointGainCorrectionCommand> correctionEdit)
                {
                    throw new CharacterCapabilityEditConflictException("character.capability-unavailable");
                }

                character.ApplyCompositionEdit(rules, correctionEdit, correctionCommand, acceptance, provider);
                break;
            default:
                throw new CharacterOperationConflictException();
        }

        await Task.CompletedTask;
        return character;
    }

    private static DndHitPointOperationResponse ProjectOperation(
        CharacterCapabilityOperationResult result,
        DndHitPointOperationPayload payload,
        CharacterContentCatalog catalog,
        ICharacterBuildPolicyResolver policies,
        IPersistedCompositionContentValidatorResolver validators)
    {
        var lifecycle = result.Operation switch
        {
            CharacterPreviewOperation
                { LifecycleState: CharacterEditOperationLifecycle.PreviewReady } => DndHitPointOperationState.PreviewReady,
            CharacterPreviewOperation
                { LifecycleState: CharacterEditOperationLifecycle.PreviewStale } => DndHitPointOperationState.PreviewStale,
            CharacterPreviewOperation
                { LifecycleState: CharacterEditOperationLifecycle.PreviewCancelled } => DndHitPointOperationState.PreviewCancelled,
            CharacterAcceptedOperationReceipt => DndHitPointOperationState.Accepted,
            _ => throw new CharacterOperationConflictException()
        };
        var accepted = result.Operation as CharacterAcceptedOperationReceipt;
        var build = DndF05BuildEndpoints.Project(
            result.State, catalog, policies, validators, accepted?.AcceptedRevision);
        var gains = payload.Gains.Select(intent =>
        {
            var saved = intent.GainId is { } gainId
                ? build.Advancement.Gains.SingleOrDefault(item => item.GainId == gainId)
                : build.Advancement.Gains.SingleOrDefault(item =>
                    item.EntryId == payload.EntryId && item.ClassLevel == intent.ClassLevel
                    && item.Role == FighterAdvancementFacts.HitPointGainRole.ClassLevelGain);
            return new DndHitPointGainResponse(
                intent.ClassLevel,
                intent.Method,
                intent.RawInput ?? (saved?.Method == FighterAdvancementFacts.HitPointGainMethod.Fixed
                    ? saved.RawInput : null),
                saved?.GainId,
                ProjectGainBase(
                    accepted is not null,
                    build.Build.Revision,
                    payload,
                    lifecycle,
                    intent,
                    saved));
        }).ToArray();
        return new(
            result.Operation.OperationId,
            lifecycle,
            payload.ExpectedRevision,
            accepted?.AcceptedRevision,
            accepted?.Status,
            build,
            Array.AsReadOnly(gains));
    }

    private static int? ProjectGainBase(
        bool isAccepted,
        long? currentRevision,
        DndHitPointOperationPayload payload,
        DndHitPointOperationState lifecycle,
        DndHitPointOperationPayload.Gain intent,
        DndAdvancementResponse.Gain? saved)
    {
        if (isAccepted)
        {
            return saved?.AcceptedBase;
        }

        if (lifecycle != DndHitPointOperationState.PreviewReady
            || payload.IntentKind != _correctionIntentKind
            || intent.Method != "application-roll"
            || intent.RawInput is not { } rawInput
            || saved?.ConstitutionModifierAtGain is not { } constitutionModifier
            || currentRevision != payload.ExpectedRevision)
        {
            return null;
        }

        return Math.Max(1, rawInput + constitutionModifier);
    }

    private static bool MatchesLifecycleRequest(
        CharacterOperationResult operation,
        DndHitPointOperationPayload? payload,
        Guid operationId,
        FighterPreviewLifecycleRequest request)
    {
        return operation.OperationId == operationId
                && payload is not null
                && payload.OperationId == operationId
                && payload.ExpectedRevision == request.ExpectedRevision
                && payload.ExpectedContent == request.ExpectedContent
                && payload.OperationKind == OperationKind(operation)
                && operation is CharacterPreviewOperation or CharacterAcceptedOperationReceipt;
    }

    private static string OperationKind(CharacterOperationResult operation)
    {
        return operation switch
        {
            CharacterPreviewOperation preview => preview.OperationKind,
            CharacterAcceptedOperationReceipt accepted => accepted.OperationKind,
            _ => throw new CharacterOperationConflictException()
        };
    }

    private static CharacterEditOperationRequest CreateOperation(
        Guid characterId,
        ICharacterCapabilityEditRequest request,
        string kind,
        object intent)
    {
        if (request.OperationId == Guid.Empty || request.ExpectedContent is null
            || request.ExpectedRevision < 0 || request.ExpectedRevision == long.MaxValue)
        {
            throw new ArgumentException("A valid operation ID, content binding and expected revision are required.");
        }

        return new(
            request.OperationId,
            kind,
            request.ExpectedContent,
            request.ExpectedRevision,
            CharacterOperationFingerprint.Create(
                characterId, kind, request.ExpectedContent, request.ExpectedRevision, intent));
    }

    private static CharacterAdvancementCapabilityProvider ResolveProvider(
        CharacterEditState state,
        CharacterContentCatalog catalog,
        ICharacterBuildPolicyResolver policies,
        IPersistedCompositionContentValidatorResolver validators)
    {
        return ResolveProvider(state.Character, catalog, policies, validators);
    }

    private static CharacterAdvancementCapabilityProvider ResolveProvider(
        Character character,
        CharacterContentCatalog catalog,
        ICharacterBuildPolicyResolver policies,
        IPersistedCompositionContentValidatorResolver validators)
    {
        var build = character.Build
            ?? throw new CharacterCapabilityEditConflictException("character.capability-unavailable");
        if (!catalog.AvailableOptions.Any(option =>
            option.RulesetId == build.RulesetId && option.Content == build.Content)
            || build.RulesetId != "DND5E5"
            || build.Content.PackId != "srd-5.2.1-f05"
            || build.Content.PackVersion is not ("1.0.0" or "1.1.0" or "1.2.0" or "1.3.0")
            || build.Content.CharacterElementId != "srd521:character:default")
        {
            throw new CharacterCapabilityEditConflictException("character.capability-unavailable");
        }

        if (policies.ValidatePinnedState(build.RulesetId, build.Content, build.Composition) is not BuildRules)
        {
            throw new CharacterCapabilityEditConflictException("character.capability-unavailable");
        }

        var key = new CharacterCapabilityKey(
            build.RulesetId, build.Content.PackId, build.Content.PackVersion,
            build.Content.CharacterElementId, "character-advancement", 1);
        var provider = validators.ResolveRequired(key, build.Composition.GetType())
            as CharacterAdvancementCapabilityProvider
            ?? throw new CharacterCapabilityEditConflictException("character.capability-unavailable");
        if (!StringComparer.Ordinal.Equals(
            catalog.GetContentPackDocument(build.Content).RawPackSha256, provider.ExpectedRawPackSha256))
        {
            throw new CharacterCapabilityEditConflictException("character.content-unavailable");
        }

        provider.ValidateAdvancementBuild(build.Composition);
        return provider;
    }

    private static DndHitPointOperationPayload? ReadPayload(CharacterOperationResult result)
    {
        return result switch
        {
            CharacterPreviewOperation preview => DeserializePayload(preview.CapabilityPayload),
            CharacterAcceptedOperationReceipt { CapabilityPayload: { } payload } => DeserializePayload(payload),
            _ => null
        };
    }

    private static DndHitPointOperationPayload DeserializePayload(string value)
    {
        try
        {
            var payload = JsonSerializer.Deserialize<DndHitPointOperationPayload>(value, _payloadJson);
            if (payload is null || payload.Version != 1
                || payload.OperationId == Guid.Empty
                || payload.ExpectedRevision < 0 || payload.ExpectedRevision == long.MaxValue
                || payload.ExpectedContent is null || payload.Gains is null
                || payload.Gains.Any(gain => gain is null || gain.ClassLevel is < 1 or > 20
                    || gain.Method is not ("fixed" or "application-roll" or "physical-roll")
                    || gain.RawInput is < 1 or > 10 && gain.RawInput is not null))
            {
                throw new JsonException();
            }

            return payload;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            throw new InvalidCharacterStateException("Saved DND operation payload is invalid.");
        }
    }

    private static string Serialize(DndHitPointOperationPayload payload)
    {
        return JsonSerializer.Serialize(payload, _payloadJson);
    }

    private static async Task<T?> ReadRequestAsync<T>(
        HttpContext context, CancellationToken cancellationToken) where T : class
    {
        if (!context.Request.HasJsonContentType())
        {
            return null;
        }

        using var buffer = new MemoryStream();
        await context.Request.Body.CopyToAsync(buffer, cancellationToken);
        return FighterHitPointGainEditParser.TryParse<T>(buffer.ToArray(), out var request)
            ? request : null;
    }

    private static string WireMethod(FighterHitPointGainMethod method)
    {
        return method switch
        {
            FighterHitPointGainMethod.Fixed => "fixed",
            FighterHitPointGainMethod.ApplicationRoll => "application-roll",
            FighterHitPointGainMethod.PhysicalRoll => "physical-roll",
            _ => throw new ArgumentOutOfRangeException(nameof(method))
        };
    }

    private static FighterAdvancementFacts.HitPointGainMethod ParseMethod(string method)
    {
        return method switch
        {
            "fixed" => FighterAdvancementFacts.HitPointGainMethod.Fixed,
            "application-roll" => FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll,
            "physical-roll" => FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll,
            _ => throw new CharacterOperationConflictException()
        };
    }

    private static IResult Invalid(string code, string detail)
    {
        return Results.Json(new CharacterConflictProblem(
                $"urn:starlights:{code.Replace('.', ':')}",
                "Invalid DND Hit Point operation.", 400, detail, code),
                statusCode: StatusCodes.Status400BadRequest,
                contentType: "application/problem+json");
    }

    private static IResult Conflict(string code, string detail)
    {
        return Results.Json(new CharacterConflictProblem(
                $"urn:starlights:{code.Replace('.', ':')}",
                "DND Hit Point operation conflict.", 409, detail, code),
                statusCode: StatusCodes.Status409Conflict,
                contentType: "application/problem+json");
    }
}

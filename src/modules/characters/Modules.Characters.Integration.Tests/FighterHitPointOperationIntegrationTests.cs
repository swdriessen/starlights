using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Modules.Characters.Integration.Tests;
using Starlights.Integration;
using Starlights.Integration.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Integration.Tests;

public sealed partial class FighterChoiceIntegrationTests
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task HitPointConfirm_WhenCandidateDoesNotMatchPayload_RejectsWithoutWriting(bool changeOperation)
    {
        // arrange
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: services =>
            {
                AddSuccessorFixture(services);
                services.RemoveAll<ICharacterEditStore>();
                services.AddScoped<ICharacterEditStore>(provider => new CountingStore(
                    ActivatorUtilities.CreateInstance<CharacterEditStore>(provider),
                    new ReadCounter(),
                    candidate => changeOperation
                        ? EditAcceptanceCandidate.Create(Guid.NewGuid(), candidate.ExpectedRevision)
                        : EditAcceptanceCandidate.Create(candidate.OperationId, candidate.ExpectedRevision + 1)));
            }))
            .Build();
        using var owner = await SignIn("owner");
        var fixture = await CreateFighterAtCurrentRevision(owner);
        var request = new FighterHitPointLevelEditRequest(
            fixture.State.Revision, fixture.Pin, Guid.NewGuid(), fixture.EntryId, 2,
            [new(2, FighterHitPointGainMethod.ApplicationRoll, null)]);
        using var preview = await Write(owner,
            $"/api/characters/{fixture.CharacterId}/advancement/gains/preview", request);
        preview.StatusCode.Should().Be(HttpStatusCode.OK);
        var before = await ReadStored(fixture.CharacterId);

        // act
        using var confirmation = await Write(owner,
            $"/api/characters/{fixture.CharacterId}/advancement/operations/{request.OperationId}/confirm",
            new FighterPreviewLifecycleRequest(request.ExpectedRevision, request.ExpectedContent));

        // assert
        confirmation.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadStored(fixture.CharacterId)).Should().Be(before);
        (await ReadOperation(fixture.CharacterId, request.OperationId))
            .LifecycleState.Should().Be("PreviewReady");
    }

    [TestMethod]
    public async Task HitPointPreviewOpenApiAndRuntimeContract_SaveOrderedRollsAndAcceptOnce()
    {
        using var owner = await SignIn("owner");
        var fixture = await CreateFighterAtCurrentRevision(owner);
        var request = new FighterHitPointLevelEditRequest(
            fixture.State.Revision,
            fixture.Pin,
            Guid.NewGuid(),
            fixture.EntryId,
            4,
            [
                new(2, FighterHitPointGainMethod.Fixed, null),
                new(3, FighterHitPointGainMethod.ApplicationRoll, null),
                new(4, FighterHitPointGainMethod.PhysicalRoll, 7)
            ]);

        var original = await ReadStored(fixture.CharacterId);
        using (var wrongPin = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains/preview",
                   request with
                   {
                       ExpectedContent = new(
                           "srd-5.2.1-f05", "1.0.0", "srd521:character:default")
                   }))
        {
            wrongPin.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        using (var substitutedRoll = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains/preview",
                   request with
                   {
                       NewGains =
                       [
                           new(2, FighterHitPointGainMethod.Fixed, null),
                           new(3, FighterHitPointGainMethod.ApplicationRoll, 5),
                           new(4, FighterHitPointGainMethod.PhysicalRoll, 7)
                       ]
                   }))
        {
            substitutedRoll.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        using var previewResponse = await Write(owner,
            $"/api/characters/{fixture.CharacterId}/advancement/gains/preview", request);
        previewResponse.StatusCode.Should().Be(HttpStatusCode.OK,
            await previewResponse.Content.ReadAsStringAsync(testContext.CancellationToken));
        var preview = (await previewResponse.Content.ReadFromJsonAsync<DndHitPointOperationResponse>(
            testContext.CancellationToken))!;
        preview.LifecycleState.Should().Be(DndHitPointOperationState.PreviewReady);
        preview.OperationId.Should().Be(request.OperationId);
        preview.ExpectedRevision.Should().Be(fixture.State.Revision);
        preview.AcceptedRevision.Should().BeNull();
        preview.Gains.Should().HaveCount(3);
        preview.Gains.Select(gain => gain.ClassLevel).Should().Equal(2, 3, 4);
        preview.Gains.Select(gain => gain.Method).Should()
            .Equal("fixed", "application-roll", "physical-roll");
        preview.Gains[0].RawInput.Should().BeNull();
        preview.Gains[1].RawInput.Should().BeInRange(1, 10);
        preview.Gains[2].RawInput.Should().Be(7);
        preview.Build.Build.Revision.Should().Be(fixture.State.Revision);

        var afterPreview = await ReadStored(fixture.CharacterId);
        afterPreview.Composition.Should().Be(original.Composition);
        afterPreview.Revision.Should().Be(original.Revision);
        afterPreview.Sheet.Should().Be(original.Sheet);
        afterPreview.ReceiptCount.Should().Be(original.ReceiptCount + 1);
        var savedPreview = await ReadOperation(fixture.CharacterId, request.OperationId);
        savedPreview.LifecycleState.Should().Be("PreviewReady");
        savedPreview.Revision.Should().BeNull();
        savedPreview.Status.Should().BeNull();
        savedPreview.CapabilityPayload.Should().NotBeNullOrWhiteSpace();

        using var retryResponse = await Write(owner,
            $"/api/characters/{fixture.CharacterId}/advancement/gains/preview", request);
        retryResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var retry = (await retryResponse.Content.ReadFromJsonAsync<DndHitPointOperationResponse>(
            testContext.CancellationToken))!;
        retry.Gains.Should().BeEquivalentTo(preview.Gains);

        using (var changed = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains/preview",
                   request with
                   {
                       NewGains =
                       [
                           new(2, FighterHitPointGainMethod.Fixed, null),
                           new(3, FighterHitPointGainMethod.ApplicationRoll, null),
                           new(4, FighterHitPointGainMethod.PhysicalRoll, 6)
                       ]
                   }))
        {
            changed.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await changed.Content.ReadAsStringAsync(testContext.CancellationToken))
                .Should().NotContain("application-roll").And.NotContain("\"rawInput\"");
        }

        using var openApiResponse = await owner.GetAsync(
            "/openapi/v1.json", testContext.CancellationToken);
        openApiResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var openApiText = await openApiResponse.Content.ReadAsStringAsync(testContext.CancellationToken);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(openApiText)));
        testContext.WriteLine($"Generated OpenAPI SHA-256: {hash}");
        using (var openApi = JsonDocument.Parse(openApiText))
        {
            var paths = openApi.RootElement.GetProperty("paths");
            foreach (var (path, method) in new[]
            {
                ("/api/characters/{characterId}/advancement/gains", "post"),
                ("/api/characters/{characterId}/advancement/gains/preview", "post"),
                ("/api/characters/{characterId}/advancement/gains/corrections", "post"),
                ("/api/characters/{characterId}/advancement/gains/corrections/preview", "post"),
                ("/api/characters/{characterId}/advancement/operations/{operationId}/confirm", "post"),
                ("/api/characters/{characterId}/advancement/operations/{operationId}/cancel", "post")
            })
            {
                paths.GetProperty(path).GetProperty(method).GetProperty("responses")
                    .GetProperty("200").GetProperty("content").GetProperty("application/json")
                    .GetProperty("schema").GetProperty("$ref").GetString()
                    .Should().Be("#/components/schemas/DndHitPointOperationResponse");
            }

            var schemas = openApi.RootElement.GetProperty("components").GetProperty("schemas");
            var gainMethod = schemas.GetProperty("FighterHitPointGainMethod");
            gainMethod.GetProperty("type").GetString().Should().Be("string");
            gainMethod.GetProperty("enum").EnumerateArray().Select(value => value.GetString())
                .Should().Equal("fixed", "application-roll", "physical-roll");
            gainMethod.GetProperty("description").GetString()
                .Should().Contain("generated by the server during preview")
                .And.Contain("Method availability depends on the operation");

            var gainRequest = schemas.GetProperty("FighterHitPointGainRequest");
            gainRequest.GetProperty("required").EnumerateArray().Select(value => value.GetString())
                .Should().Contain(["classLevel", "method", "rawInput"]);
            gainRequest.GetProperty("properties").GetProperty("method").GetProperty("$ref").GetString()
                .Should().Be("#/components/schemas/FighterHitPointGainMethod");
            AssertPhysicalInputSchema(gainRequest.GetProperty("properties").GetProperty("rawInput"));
            gainRequest.GetProperty("description").GetString()
                .Should().Contain("Direct edits accept fixed and physical-roll methods")
                .And.Contain("previews may also request an application-roll");

            var correctionRequest = schemas.GetProperty("FighterGainCorrectionRequest");
            correctionRequest.GetProperty("required").EnumerateArray().Select(value => value.GetString())
                .Should().Contain(["method", "rawInput"]);
            correctionRequest.GetProperty("properties").GetProperty("method").GetProperty("$ref").GetString()
                .Should().Be("#/components/schemas/FighterHitPointGainMethod");
            AssertPhysicalInputSchema(correctionRequest.GetProperty("properties").GetProperty("rawInput"));
            correctionRequest.GetProperty("description").GetString()
                .Should().Contain("Direct corrections accept fixed and physical-roll methods")
                .And.Contain("correction previews may also request an application-roll");

            var levelEdit = schemas.GetProperty("FighterHitPointLevelEditRequest");
            levelEdit.GetProperty("properties").GetProperty("newGains").GetProperty("items")
                .GetProperty("$ref").GetString().Should().Be("#/components/schemas/FighterHitPointGainRequest");
            foreach (var (path, requestSchema) in new[]
            {
                ("/api/characters/{characterId}/advancement/gains", "FighterHitPointLevelEditRequest"),
                ("/api/characters/{characterId}/advancement/gains/preview", "FighterHitPointLevelEditRequest"),
                ("/api/characters/{characterId}/advancement/gains/corrections", "FighterGainCorrectionRequest"),
                ("/api/characters/{characterId}/advancement/gains/corrections/preview", "FighterGainCorrectionRequest")
            })
            {
                paths.GetProperty(path).GetProperty("post").GetProperty("requestBody")
                    .GetProperty("content").GetProperty("application/json").GetProperty("schema")
                    .GetProperty("$ref").GetString()
                    .Should().Be($"#/components/schemas/{requestSchema}");
            }

            var binding = schemas.GetProperty("FighterHitPointLevelEditRequest")
                .GetProperty("properties").GetProperty("expectedContent");
            binding.GetProperty("additionalProperties").GetBoolean().Should().BeFalse();
            binding.GetProperty("required").EnumerateArray().Select(value => value.GetString())
                .Should().Contain(["packId", "packVersion", "characterElementId"]);
        }

        using var confirmResponse = await Write(owner,
            $"/api/characters/{fixture.CharacterId}/advancement/operations/{request.OperationId}/confirm",
            new FighterPreviewLifecycleRequest(request.ExpectedRevision, request.ExpectedContent));
        confirmResponse.StatusCode.Should().Be(HttpStatusCode.OK,
            await confirmResponse.Content.ReadAsStringAsync(testContext.CancellationToken));
        var accepted = (await confirmResponse.Content.ReadFromJsonAsync<DndHitPointOperationResponse>(
            testContext.CancellationToken))!;
        accepted.LifecycleState.Should().Be(DndHitPointOperationState.Accepted);
        accepted.AcceptedRevision.Should().Be(fixture.State.Revision + 1);
        accepted.Gains.Select(gain => gain.RawInput).Should().Equal(6, preview.Gains[1].RawInput, 7);
        accepted.Gains.Select(gain => gain.AcceptedBase).Should().Equal(8,
            Math.Max(1, preview.Gains[1].RawInput!.Value + 2), 9);
        accepted.Build.Build.Revision.Should().Be(accepted.AcceptedRevision);

        var committed = await ReadStored(fixture.CharacterId);
        committed.Revision.Should().Be(accepted.AcceptedRevision);
        using var confirmReplay = await Write(owner,
            $"/api/characters/{fixture.CharacterId}/advancement/operations/{request.OperationId}/confirm",
            new FighterPreviewLifecycleRequest(request.ExpectedRevision, request.ExpectedContent));
        confirmReplay.StatusCode.Should().Be(HttpStatusCode.OK);
        var replay = (await confirmReplay.Content.ReadFromJsonAsync<DndHitPointOperationResponse>(
            testContext.CancellationToken))!;
        replay.AcceptedRevision.Should().Be(accepted.AcceptedRevision);
        replay.Gains.Should().BeEquivalentTo(accepted.Gains);
        (await ReadStored(fixture.CharacterId)).Should().Be(committed);

        var savedAccepted = await ReadOperation(fixture.CharacterId, request.OperationId);
        var later = await Action(owner, fixture.CharacterId, "name",
            new NameCharacterRequest(committed.Revision, Guid.NewGuid(), "Later revision"));
        var afterLater = await ReadStored(fixture.CharacterId);
        using var other = await SignIn("other");
        using (var denied = await Write(other,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains/preview", request))
        {
            denied.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await denied.Content.ReadAsStringAsync(testContext.CancellationToken))
                .Should().NotContain("application-roll").And.NotContain("\"rawInput\"");
        }

        using var acceptedPrepare = await Write(owner,
            $"/api/characters/{fixture.CharacterId}/advancement/gains/preview", request);
        acceptedPrepare.StatusCode.Should().Be(HttpStatusCode.OK,
            await acceptedPrepare.Content.ReadAsStringAsync(testContext.CancellationToken));
        var prepareReplay = (await acceptedPrepare.Content.ReadFromJsonAsync<DndHitPointOperationResponse>(
            testContext.CancellationToken))!;
        prepareReplay.LifecycleState.Should().Be(DndHitPointOperationState.Accepted);
        prepareReplay.OperationId.Should().Be(request.OperationId);
        prepareReplay.AcceptedRevision.Should().Be(accepted.AcceptedRevision);
        prepareReplay.Build.Build.AcceptedRevision.Should().Be(accepted.AcceptedRevision);
        prepareReplay.Build.Build.Revision.Should().Be(later.Revision);
        prepareReplay.Gains.Should().BeEquivalentTo(accepted.Gains);
        var replayedOperation = await ReadOperation(fixture.CharacterId, request.OperationId);
        replayedOperation.CapabilityPayload.Should().Be(savedAccepted.CapabilityPayload);
        replayedOperation.CapabilityPayloadDigest.Should().Be(savedAccepted.CapabilityPayloadDigest);
        (await ReadStored(fixture.CharacterId)).Should().Be(afterLater);

        using (var changedAccepted = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains/preview",
                   request with { TargetClassLevel = 3 }))
        {
            changedAccepted.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }
        using (var crossKind = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains/corrections/preview",
                   new FighterGainCorrectionRequest(request.ExpectedRevision, request.ExpectedContent,
                       request.OperationId, accepted.Gains[2].GainId!.Value,
                       FighterHitPointGainMethod.ApplicationRoll, null)))
        {
            crossKind.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }
        (await ReadStored(fixture.CharacterId)).Should().Be(afterLater);
    }

    [TestMethod]
    public async Task HitPointPreviewReturnsStaleAndCancelledStatesAndHidesUnauthorizedOperation()
    {
        using var owner = await SignIn("owner");
        using var other = await SignIn("other");
        var fixture = await CreateFighterAtCurrentRevision(owner);
        var first = new FighterHitPointLevelEditRequest(
            fixture.State.Revision, fixture.Pin, Guid.NewGuid(), fixture.EntryId, 2,
            [new(2, FighterHitPointGainMethod.ApplicationRoll, null)]);

        using (var preview = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains/preview", first))
        {
            preview.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var changed = await Action(owner, fixture.CharacterId, "name",
            new NameCharacterRequest(fixture.State.Revision, Guid.NewGuid(), "Revision advanced"));
        var afterName = await ReadStored(fixture.CharacterId);
        using (var confirm = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/operations/{first.OperationId}/confirm",
                   new FighterPreviewLifecycleRequest(first.ExpectedRevision, first.ExpectedContent)))
        {
            confirm.StatusCode.Should().Be(HttpStatusCode.OK,
                await confirm.Content.ReadAsStringAsync(testContext.CancellationToken));
            var result = (await confirm.Content.ReadFromJsonAsync<DndHitPointOperationResponse>(
                testContext.CancellationToken))!;
            result.LifecycleState.Should().Be(DndHitPointOperationState.PreviewStale);
            result.AcceptedRevision.Should().BeNull();
            result.Build.Build.Revision.Should().Be(changed.Revision);
        }

        (await ReadStored(fixture.CharacterId)).Should().Be(afterName);
        (await ReadOperation(fixture.CharacterId, first.OperationId)).LifecycleState.Should().Be("PreviewStale");

        var second = first with
        {
            ExpectedRevision = changed.Revision,
            OperationId = Guid.NewGuid()
        };
        using (var preview = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains/preview", second))
        {
            preview.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var beforeCancel = await ReadStored(fixture.CharacterId);
        using (var denied = await Write(other,
                   $"/api/characters/{fixture.CharacterId}/advancement/operations/{second.OperationId}/cancel",
                   new FighterPreviewLifecycleRequest(second.ExpectedRevision, second.ExpectedContent)))
        {
            denied.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        (await ReadOperation(fixture.CharacterId, second.OperationId)).LifecycleState.Should().Be("PreviewReady");
        using (var cancel = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/operations/{second.OperationId}/cancel",
                   new FighterPreviewLifecycleRequest(second.ExpectedRevision, second.ExpectedContent)))
        {
            cancel.StatusCode.Should().Be(HttpStatusCode.OK);
            var result = (await cancel.Content.ReadFromJsonAsync<DndHitPointOperationResponse>(
                testContext.CancellationToken))!;
            result.LifecycleState.Should().Be(DndHitPointOperationState.PreviewCancelled);
        }

        (await ReadStored(fixture.CharacterId)).Should().Be(beforeCancel);
        (await ReadOperation(fixture.CharacterId, second.OperationId)).LifecycleState.Should().Be("PreviewCancelled");
    }

    [TestMethod]
    public async Task HitPointConfirm_WhenStoredPinChanges_ReturnsDurableStaleWithoutChangingCharacter()
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: AddWeaponFixture))
            .Build();
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = "1.2.0",
            CharacterElementId = "srd521:character:default", Name = "Fighter"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created,
            await create.Content.ReadAsStringAsync(testContext.CancellationToken));
        var characterId = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(
            testContext.CancellationToken))!.Id;
        var state = await Action(owner, characterId, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(0, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        state = await Action(owner, characterId, "ability-scores",
            new AssignCharacterAbilitiesRequest(state.Revision, Guid.NewGuid(),
                new Dictionary<string, int>(StringComparer.Ordinal) { ["constitution"] = 14 }));
        state = await Action(owner, characterId, "choices",
            new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), _selection, [_fighter]));
        var entryId = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            (await ReadStored(characterId)).Composition)).Advancement!.Entries.Single().EntryId;
        var fixture = (CharacterId: characterId, State: state, EntryId: Guid.Parse(entryId),
            Pin: new CharacterContentBinding("srd-5.2.1-f05", "1.2.0", "srd521:character:default"));
        var request = new FighterHitPointLevelEditRequest(
            fixture.State.Revision, fixture.Pin, Guid.NewGuid(), fixture.EntryId, 2,
            [new(2, FighterHitPointGainMethod.ApplicationRoll, null)]);
        var previewPath = $"/api/characters/{fixture.CharacterId}/advancement/gains/preview";
        var confirmPath = $"/api/characters/{fixture.CharacterId}/advancement/operations/{request.OperationId}/confirm";

        using (var wrongPin = await Write(owner, previewPath, request with
               {
                   ExpectedContent = new(fixture.Pin.PackId, "1.0.0", fixture.Pin.CharacterElementId)
               }))
        {
            wrongPin.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        await using (var context = await _host.Services
            .GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            (await context.Set<CharacterEditOperationRecord>().AnyAsync(
                row => row.CharacterId == new CharacterId(fixture.CharacterId)
                    && row.OperationId == request.OperationId, testContext.CancellationToken)).Should().BeFalse();
        }

        using var previewResponse = await Write(owner, previewPath, request);
        previewResponse.StatusCode.Should().Be(HttpStatusCode.OK,
            await previewResponse.Content.ReadAsStringAsync(testContext.CancellationToken));
        var preview = (await previewResponse.Content.ReadFromJsonAsync<DndHitPointOperationResponse>(
            testContext.CancellationToken))!;
        preview.LifecycleState.Should().Be(DndHitPointOperationState.PreviewReady);
        preview.Gains.Single().RawInput.Should().BeInRange(1, 10);
        var savedPreview = await ReadOperation(fixture.CharacterId, request.OperationId);
        savedPreview.LifecycleState.Should().Be("PreviewReady");
        savedPreview.Revision.Should().BeNull();
        savedPreview.Status.Should().BeNull();
        savedPreview.CapabilityPayload.Should().NotBeNullOrWhiteSpace();
        var beforePinChange = await ReadPinChangeFacts(fixture.CharacterId);

        // Reopen with both supported weapon-era packs. This test-only change is not a migration.
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var currentOwner = await SignIn("owner");
        using var other = await SignIn("other");
        await using (var context = await _host.Services
            .GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var build = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(fixture.CharacterId), testContext.CancellationToken);
            build.PackVersion.Should().Be(fixture.Pin.PackVersion);
            build.PackVersion = "1.3.0";
            await context.SaveChangesAsync(testContext.CancellationToken);
        }

        var currentPin = new CharacterContentBinding(
            fixture.Pin.PackId, "1.3.0", fixture.Pin.CharacterElementId);
        (await ReadContentBinding(fixture.CharacterId)).Should().Be(currentPin);
        var beforeConfirm = await ReadPinChangeFacts(fixture.CharacterId);
        beforeConfirm.Should().Be(beforePinChange);
        using (var currentBuild = await currentOwner.GetAsync(
                   $"/api/characters/{fixture.CharacterId}/advancement/build", testContext.CancellationToken))
        {
            currentBuild.StatusCode.Should().Be(HttpStatusCode.OK,
                await currentBuild.Content.ReadAsStringAsync(testContext.CancellationToken));
            var build = (await currentBuild.Content.ReadFromJsonAsync<DndF05BuildResponse>(
                testContext.CancellationToken))!;
            build.Build.Content.Should().BeEquivalentTo(currentPin);
            build.Build.Revision.Should().Be(request.ExpectedRevision);
        }

        var originalBinding = new FighterPreviewLifecycleRequest(request.ExpectedRevision, request.ExpectedContent);
        using (var denied = await Write(other, confirmPath, originalBinding))
        {
            denied.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        using (var changedBinding = await Write(currentOwner, confirmPath,
                   new FighterPreviewLifecycleRequest(request.ExpectedRevision, currentPin)))
        {
            changedBinding.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        (await ReadOperation(fixture.CharacterId, request.OperationId)).LifecycleState.Should().Be("PreviewReady");
        (await ReadPinChangeFacts(fixture.CharacterId)).Should().Be(beforeConfirm);

        using var confirm = await Write(currentOwner, confirmPath, originalBinding);
        confirm.StatusCode.Should().Be(HttpStatusCode.OK,
            await confirm.Content.ReadAsStringAsync(testContext.CancellationToken));
        var stale = (await confirm.Content.ReadFromJsonAsync<DndHitPointOperationResponse>(
            testContext.CancellationToken))!;
        stale.OperationId.Should().Be(request.OperationId);
        stale.LifecycleState.Should().Be(DndHitPointOperationState.PreviewStale);
        stale.ExpectedRevision.Should().Be(request.ExpectedRevision);
        stale.AcceptedRevision.Should().BeNull();
        stale.ProcessingStatus.Should().BeNull();
        stale.Build.Build.Content.Should().BeEquivalentTo(currentPin);
        stale.Build.Build.Revision.Should().Be(request.ExpectedRevision);
        stale.Gains.Should().BeEquivalentTo(preview.Gains);

        var storedStale = await ReadOperation(fixture.CharacterId, request.OperationId);
        storedStale.LifecycleState.Should().Be("PreviewStale");
        storedStale.Revision.Should().BeNull();
        storedStale.Status.Should().BeNull();
        storedStale.CapabilityPayload.Should().Be(savedPreview.CapabilityPayload);
        storedStale.CapabilityPayloadDigest.Should().Be(savedPreview.CapabilityPayloadDigest);
        (await ReadPinChangeFacts(fixture.CharacterId)).Should().Be(beforeConfirm);

        using var retry = await Write(currentOwner, confirmPath, originalBinding);
        retry.StatusCode.Should().Be(HttpStatusCode.OK,
            await retry.Content.ReadAsStringAsync(testContext.CancellationToken));
        var replay = (await retry.Content.ReadFromJsonAsync<DndHitPointOperationResponse>(
            testContext.CancellationToken))!;
        replay.Should().BeEquivalentTo(stale);
        var storedRetry = await ReadOperation(fixture.CharacterId, request.OperationId);
        storedRetry.LifecycleState.Should().Be("PreviewStale");
        storedRetry.Revision.Should().BeNull();
        storedRetry.Status.Should().BeNull();
        storedRetry.CapabilityPayload.Should().Be(savedPreview.CapabilityPayload);
        storedRetry.CapabilityPayloadDigest.Should().Be(savedPreview.CapabilityPayloadDigest);
        (await ReadPinChangeFacts(fixture.CharacterId)).Should().Be(beforeConfirm);
        (await ReadContentBinding(fixture.CharacterId)).Should().Be(currentPin);
    }

    [TestMethod]
    public async Task HitPointCorrectionPreviewReplaysSavedRollAndDirectPhysicalCorrectionIsOneGain()
    {
        using var owner = await SignIn("owner");
        var fixture = await CreateFighterAtCurrentRevision(owner);
        var gains = new FighterHitPointLevelEditRequest(
            fixture.State.Revision,
            fixture.Pin,
            Guid.NewGuid(),
            fixture.EntryId,
            3,
            [
                new(2, FighterHitPointGainMethod.Fixed, null),
                new(3, FighterHitPointGainMethod.PhysicalRoll, 5)
            ]);
        using (var accepted = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains", gains))
        {
            accepted.StatusCode.Should().Be(HttpStatusCode.OK,
                await accepted.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var current = await ReadStored(fixture.CharacterId);
        using (var directLevelCollision = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains/preview",
                   gains with
                   {
                       NewGains =
                       [
                           new(2, FighterHitPointGainMethod.ApplicationRoll, null),
                           new(3, FighterHitPointGainMethod.PhysicalRoll, 5)
                       ]
                   }))
        {
            directLevelCollision.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }
        (await ReadStored(fixture.CharacterId)).Should().Be(current);
        using var buildResponse = await owner.GetAsync(
            $"/api/characters/{fixture.CharacterId}/advancement/build", testContext.CancellationToken);
        var build = (await buildResponse.Content.ReadFromJsonAsync<DndF05BuildResponse>(
            testContext.CancellationToken))!;
        var target = build.Advancement.Gains.Single(gain => gain.ClassLevel == 3);
        var correction = new FighterGainCorrectionRequest(
            current.Revision, fixture.Pin, Guid.NewGuid(), target.GainId,
            FighterHitPointGainMethod.ApplicationRoll, null);
        using (var substitutedCorrectionRoll = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains/corrections/preview",
                   correction with { RawInput = 4 }))
        {
            substitutedCorrectionRoll.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        using var previewResponse = await Write(owner,
            $"/api/characters/{fixture.CharacterId}/advancement/gains/corrections/preview", correction);
        previewResponse.StatusCode.Should().Be(HttpStatusCode.OK,
            await previewResponse.Content.ReadAsStringAsync(testContext.CancellationToken));
        var preview = (await previewResponse.Content.ReadFromJsonAsync<DndHitPointOperationResponse>(
            testContext.CancellationToken))!;
        var savedRoll = preview.Gains.Single().RawInput!.Value;
        preview.Gains.Single().AcceptedBase.Should().Be(
            Math.Max(1, savedRoll + target.ConstitutionModifierAtGain!.Value));

        using var confirmResponse = await Write(owner,
            $"/api/characters/{fixture.CharacterId}/advancement/operations/{correction.OperationId}/confirm",
            new FighterPreviewLifecycleRequest(correction.ExpectedRevision, correction.ExpectedContent));
        confirmResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var corrected = (await confirmResponse.Content.ReadFromJsonAsync<DndHitPointOperationResponse>(
            testContext.CancellationToken))!;
        corrected.Gains.Single().GainId.Should().Be(target.GainId);
        corrected.Gains.Single().RawInput.Should().Be(savedRoll);
        corrected.Gains.Single().AcceptedBase.Should().Be(Math.Max(1, savedRoll + 2));
        var acceptedState = await ReadStored(fixture.CharacterId);

        using (var crossRouteReuse = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains/corrections",
                   correction with
                   {
                       Method = FighterHitPointGainMethod.PhysicalRoll,
                       RawInput = 3
                   }))
        {
            crossRouteReuse.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }
        (await ReadStored(fixture.CharacterId)).Should().Be(acceptedState);

        using var confirmReplay = await Write(owner,
            $"/api/characters/{fixture.CharacterId}/advancement/operations/{correction.OperationId}/confirm",
            new FighterPreviewLifecycleRequest(correction.ExpectedRevision, correction.ExpectedContent));
        confirmReplay.StatusCode.Should().Be(HttpStatusCode.OK);
        var replay = (await confirmReplay.Content.ReadFromJsonAsync<DndHitPointOperationResponse>(
            testContext.CancellationToken))!;
        replay.Gains.Single().RawInput.Should().Be(savedRoll);
        (await ReadStored(fixture.CharacterId)).Should().Be(acceptedState);

        var acceptedOperation = await ReadOperation(fixture.CharacterId, correction.OperationId);
        using var prepareReplay = await Write(owner,
            $"/api/characters/{fixture.CharacterId}/advancement/gains/corrections/preview", correction);
        prepareReplay.StatusCode.Should().Be(HttpStatusCode.OK,
            await prepareReplay.Content.ReadAsStringAsync(testContext.CancellationToken));
        var retriedCorrection = (await prepareReplay.Content.ReadFromJsonAsync<DndHitPointOperationResponse>(
            testContext.CancellationToken))!;
        retriedCorrection.LifecycleState.Should().Be(DndHitPointOperationState.Accepted);
        retriedCorrection.OperationId.Should().Be(correction.OperationId);
        retriedCorrection.AcceptedRevision.Should().Be(corrected.AcceptedRevision);
        retriedCorrection.Build.Build.Revision.Should().Be(acceptedState.Revision);
        retriedCorrection.Gains.Should().BeEquivalentTo(corrected.Gains);
        var retriedOperation = await ReadOperation(fixture.CharacterId, correction.OperationId);
        retriedOperation.CapabilityPayload.Should().Be(acceptedOperation.CapabilityPayload);
        retriedOperation.CapabilityPayloadDigest.Should().Be(acceptedOperation.CapabilityPayloadDigest);
        (await ReadStored(fixture.CharacterId)).Should().Be(acceptedState);

        using var other = await SignIn("other");
        using (var denied = await Write(other,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains/corrections/preview", correction))
        {
            denied.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await denied.Content.ReadAsStringAsync(testContext.CancellationToken))
                .Should().NotContain("application-roll").And.NotContain("\"rawInput\"");
        }
        using (var changedCorrection = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains/corrections/preview",
                   correction with { GainId = build.Advancement.Gains.Single(gain => gain.ClassLevel == 2).GainId }))
        {
            changedCorrection.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        var physical = new FighterGainCorrectionRequest(
            acceptedState.Revision,
            fixture.Pin,
            Guid.NewGuid(),
            target.GainId,
            FighterHitPointGainMethod.PhysicalRoll,
            1);
        using var physicalResponse = await Write(owner,
            $"/api/characters/{fixture.CharacterId}/advancement/gains/corrections", physical);
        physicalResponse.StatusCode.Should().Be(HttpStatusCode.OK,
            await physicalResponse.Content.ReadAsStringAsync(testContext.CancellationToken));
        var physicalResult = (await physicalResponse.Content.ReadFromJsonAsync<DndHitPointOperationResponse>(
            testContext.CancellationToken))!;
        physicalResult.Gains.Single().Method.Should().Be("physical-roll");
        physicalResult.Gains.Single().RawInput.Should().Be(1);
        physicalResult.Gains.Single().AcceptedBase.Should().Be(3);
        var afterPhysical = await ReadStored(fixture.CharacterId);

        using var physicalReplay = await Write(owner,
            $"/api/characters/{fixture.CharacterId}/advancement/gains/corrections", physical);
        physicalReplay.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadStored(fixture.CharacterId)).Should().Be(afterPhysical);

        using var directCollision = await Write(owner,
            $"/api/characters/{fixture.CharacterId}/advancement/gains/corrections/preview",
            physical with { Method = FighterHitPointGainMethod.ApplicationRoll, RawInput = null });
        directCollision.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadStored(fixture.CharacterId)).Should().Be(afterPhysical);
    }

    [TestMethod]
    public async Task HitPointGainRequestInputRulesMatchLevelAndCorrectionRoutes()
    {
        using var owner = await SignIn("owner");
        var fixture = await CreateFighterAtCurrentRevision(owner);
        var initialLevelEdit = new FighterHitPointLevelEditRequest(
            fixture.State.Revision,
            fixture.Pin,
            Guid.NewGuid(),
            fixture.EntryId,
            3,
            [
                new(2, FighterHitPointGainMethod.PhysicalRoll, 1),
                new(3, FighterHitPointGainMethod.PhysicalRoll, 10)
            ]);
        using (var levelEdit = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains", initialLevelEdit))
        {
            levelEdit.StatusCode.Should().Be(HttpStatusCode.OK,
                await levelEdit.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        using var buildResponse = await owner.GetAsync(
            $"/api/characters/{fixture.CharacterId}/advancement/build", testContext.CancellationToken);
        buildResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var build = (await buildResponse.Content.ReadFromJsonAsync<DndF05BuildResponse>(
            testContext.CancellationToken))!;
        var levelTwoGain = build.Advancement.Gains.Single(gain => gain.ClassLevel == 2);
        var levelThreeGain = build.Advancement.Gains.Single(gain => gain.ClassLevel == 3);
        var current = await ReadStored(fixture.CharacterId);

        foreach (var correction in new[]
        {
            new FighterGainCorrectionRequest(current.Revision, fixture.Pin, Guid.NewGuid(),
                levelTwoGain.GainId, FighterHitPointGainMethod.PhysicalRoll, 10),
            new FighterGainCorrectionRequest(current.Revision + 1, fixture.Pin, Guid.NewGuid(),
                levelThreeGain.GainId, FighterHitPointGainMethod.PhysicalRoll, 1)
        })
        {
            using var response = await Write(owner,
                $"/api/characters/{fixture.CharacterId}/advancement/gains/corrections", correction);
            response.StatusCode.Should().Be(HttpStatusCode.OK,
                await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var unchanged = await ReadStored(fixture.CharacterId);
        var invalidInputs = new (string Method, object? RawInput, bool IncludeRawInput)[]
        {
            ("physical-roll", 0, true),
            ("physical-roll", 11, true),
            ("physical-roll", 1.5d, true),
            ("physical-roll", null, true),
            ("physical-roll", null, false),
            ("fixed", 4, true),
            ("application-roll", 4, true),
            ("starting", null, true)
        };
        var levelPaths = new[]
        {
            $"/api/characters/{fixture.CharacterId}/advancement/gains",
            $"/api/characters/{fixture.CharacterId}/advancement/gains/preview"
        };
        var correctionPaths = new[]
        {
            $"/api/characters/{fixture.CharacterId}/advancement/gains/corrections",
            $"/api/characters/{fixture.CharacterId}/advancement/gains/corrections/preview"
        };

        foreach (var (method, rawInput, includeRawInput) in invalidInputs)
        {
            foreach (var path in levelPaths)
            {
                var gain = new Dictionary<string, object?>
                {
                    ["classLevel"] = 4,
                    ["method"] = method
                };
                if (includeRawInput)
                {
                    gain["rawInput"] = rawInput;
                }

                var request = new Dictionary<string, object?>
                {
                    ["expectedRevision"] = unchanged.Revision,
                    ["expectedContent"] = fixture.Pin,
                    ["operationId"] = Guid.NewGuid(),
                    ["entryId"] = fixture.EntryId,
                    ["targetClassLevel"] = 4,
                    ["newGains"] = new[] { gain }
                };
                using var response = await Write(owner, path, request);
                response.StatusCode.Should().Be(HttpStatusCode.BadRequest,
                    await response.Content.ReadAsStringAsync(testContext.CancellationToken));
                (await ReadStored(fixture.CharacterId)).Should().Be(unchanged);
            }

            foreach (var path in correctionPaths)
            {
                var request = new Dictionary<string, object?>
                {
                    ["expectedRevision"] = unchanged.Revision,
                    ["expectedContent"] = fixture.Pin,
                    ["operationId"] = Guid.NewGuid(),
                    ["gainId"] = levelTwoGain.GainId,
                    ["method"] = method
                };
                if (includeRawInput)
                {
                    request["rawInput"] = rawInput;
                }

                using var response = await Write(owner, path, request);
                response.StatusCode.Should().Be(HttpStatusCode.BadRequest,
                    await response.Content.ReadAsStringAsync(testContext.CancellationToken));
                (await ReadStored(fixture.CharacterId)).Should().Be(unchanged);
            }
        }

        using (var levelApplicationRoll = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains",
                   new FighterHitPointLevelEditRequest(
                       unchanged.Revision, fixture.Pin, Guid.NewGuid(), fixture.EntryId, 4,
                       [new(4, FighterHitPointGainMethod.ApplicationRoll, null)])))
        {
            levelApplicationRoll.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadStored(fixture.CharacterId)).Should().Be(unchanged);
        }

        using (var correctionApplicationRoll = await Write(owner,
                   $"/api/characters/{fixture.CharacterId}/advancement/gains/corrections",
                   new FighterGainCorrectionRequest(
                       unchanged.Revision, fixture.Pin, Guid.NewGuid(), levelTwoGain.GainId,
                       FighterHitPointGainMethod.ApplicationRoll, null)))
        {
            correctionApplicationRoll.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadStored(fixture.CharacterId)).Should().Be(unchanged);
        }
    }

    [TestMethod]
    public async Task HitPointCorrectionPreviewInvalidMetadataReturnsTypedProblemWithoutReservation()
    {
        using var owner = await SignIn("owner");
        var fixture = await CreateFighterAtCurrentRevision(owner);
        var before = await ReadStored(fixture.CharacterId);
        var path = $"/api/characters/{fixture.CharacterId}/advancement/gains/corrections/preview";
        var gainId = Guid.NewGuid();
        var validId = Guid.NewGuid();
        object[] invalid =
        [
            new { expectedRevision = before.Revision, expectedContent = fixture.Pin, operationId = Guid.Empty,
                gainId, method = "application-roll", rawInput = (int?)null },
            new { expectedRevision = -1L, expectedContent = fixture.Pin, operationId = validId,
                gainId, method = "application-roll", rawInput = (int?)null },
            new { expectedRevision = long.MaxValue, expectedContent = fixture.Pin, operationId = validId,
                gainId, method = "application-roll", rawInput = (int?)null },
            new { expectedRevision = before.Revision, operationId = validId,
                gainId, method = "application-roll", rawInput = (int?)null },
            new { expectedRevision = before.Revision, expectedContent = (object?)null, operationId = validId,
                gainId, method = "application-roll", rawInput = (int?)null },
            new { expectedRevision = before.Revision,
                expectedContent = new { packId = "", packVersion = "1.1.0", characterElementId = "srd521:character:default" },
                operationId = validId, gainId, method = "application-roll", rawInput = (int?)null },
            new { expectedRevision = before.Revision,
                expectedContent = new { packId = "srd-5.2.1-f05", packVersion = "latest", characterElementId = "srd521:character:default" },
                operationId = validId, gainId, method = "application-roll", rawInput = (int?)null }
        ];

        foreach (var request in invalid)
        {
            using var response = await Write(owner, path, request);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest,
                await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            problem.RootElement.GetProperty("code").GetString().Should().Be("character.invalid-hit-point-correction");
            problem.RootElement.GetProperty("status").GetInt32().Should().Be(400);
            problem.RootElement.GetProperty("detail").GetString().Should().Be("The Hit Point correction input is invalid.");
            (await ReadStored(fixture.CharacterId)).Should().Be(before);
        }

        using (var wrongPin = await Write(owner, path,
                   new FighterGainCorrectionRequest(before.Revision,
                       new CharacterContentBinding("srd-5.2.1-f05", "1.0.0", "srd521:character:default"),
                       validId, gainId, FighterHitPointGainMethod.ApplicationRoll, null)))
        {
            wrongPin.StatusCode.Should().Be(HttpStatusCode.Conflict);
            wrongPin.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
            using var problem = JsonDocument.Parse(await wrongPin.Content.ReadAsStringAsync(testContext.CancellationToken));
            problem.RootElement.GetProperty("code").GetString().Should().Be("character.operation-conflict");
            problem.RootElement.GetProperty("status").GetInt32().Should().Be(409);
        }
        (await ReadStored(fixture.CharacterId)).Should().Be(before);

        await using var context = await _host.Services
            .GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken);
        (await context.Set<CharacterEditOperationRecord>().AnyAsync(
            row => row.CharacterId == new CharacterId(fixture.CharacterId)
                && (row.OperationId == validId || row.OperationId == Guid.Empty),
            testContext.CancellationToken)).Should().BeFalse();
    }

    private static void AssertPhysicalInputSchema(JsonElement schema)
    {
        var type = schema.GetProperty("type");
        var types = type.ValueKind == JsonValueKind.Array
            ? type.EnumerateArray().Select(value => value.GetString()).ToArray()
            : [type.GetString()];
        types.Should().Contain(["integer", "null"]);
        schema.GetProperty("format").GetString().Should().Be("int32");
        schema.GetProperty("minimum").GetInt32().Should().Be(1);
        schema.GetProperty("maximum").GetInt32().Should().Be(10);
        schema.GetProperty("description").GetString()
            .Should().Contain("Must be null for fixed and application-roll methods")
            .And.Contain("player-reported integer result from 1 through 10")
            .And.Contain("generated by the server during preview");
    }

    private async Task<(Guid CharacterId, CharacterBuildResponse State, Guid EntryId, CharacterContentBinding Pin)>
        CreateFighterAtCurrentRevision(HttpClient owner)
    {
        var characterId = await CreateSuccessor(owner);
        var state = await Action(owner, characterId, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(0, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        state = await Action(owner, characterId, "ability-scores",
            new AssignCharacterAbilitiesRequest(state.Revision, Guid.NewGuid(),
                new Dictionary<string, int>(StringComparer.Ordinal) { ["constitution"] = 14 }));
        state = await Action(owner, characterId, "choices",
            new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), _selection, [_fighter]));
        var stored = await ReadStored(characterId);
        var entryId = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(stored.Composition))
            .Advancement!.Entries.Single().EntryId;
        return (characterId, state, Guid.Parse(entryId),
            new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default"));
    }

    private async Task<CharacterEditOperationRecord> ReadOperation(Guid characterId, Guid operationId)
    {
        await using var context = await _host.Services
            .GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken);
        return await context.Set<CharacterEditOperationRecord>().AsNoTracking()
            .SingleAsync(record => record.CharacterId == new CharacterId(characterId)
                && record.OperationId == operationId, testContext.CancellationToken);
    }

    private async Task<string> ReadPinChangeFacts(Guid characterId)
    {
        await using var context = await _host.Services
            .GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken);
        var record = await context.Set<CharacterBuildRecord>().AsNoTracking()
            .Include(row => row.Character)
            .SingleAsync(row => row.CharacterId == new CharacterId(characterId), testContext.CancellationToken);
        return JsonSerializer.Serialize(new
        {
            record.CharacterId,
            record.Character.Name,
            record.Character.OwnerId,
            record.Character.RulesetId,
            record.PackId,
            record.CharacterElementId,
            record.Composition,
            record.NavigationJson,
            record.Revision,
            record.Status,
            record.OperationId,
            record.Failure,
            record.Sheet,
            record.SheetRevision
        });
    }
}

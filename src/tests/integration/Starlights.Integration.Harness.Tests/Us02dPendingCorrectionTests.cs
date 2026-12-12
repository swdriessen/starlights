using System.Net;
using System.Net.Http.Json;
using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Platform.Hosting;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class Us02dPendingCorrectionTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task PendingCorrection_SurvivesReopenAndResolvesWithRealModifier()
    {
        // arrange
        await using var environment = new IntegrationTestEnvironment();
        var roller = new CountingRoller();
        var builder = new IntegrationHostBuilder().WithDriverAssemblies(typeof(Us02dPendingCorrectionTests).Assembly)
            .WithTestContext(TestContext).WithTestEnvironment(environment).WithAuthoredProgressionTestPack()
            .ConfigureServices(services =>
            {
                services.RemoveAll<IHitPointDieRoller>();
                services.AddSingleton<IHitPointDieRoller>(roller);
            });
        await builder.WithIsolatedApplicationStorageAsync(environment.DataDirectory, TestContext.CancellationToken);
        await using var host = builder.Build();
        using var client = host.CreateClient();
        using var created = await client.PostAsJsonAsync("/api/characters", new
        {
            name = "Pending correction", rulesetId = "DND5E5", packId = AuthoredTestPackExtensions.Content.PackId,
            packVersion = AuthoredTestPackExtensions.Content.PackVersion,
            characterElementId = AuthoredTestPackExtensions.Content.CharacterElementId
        }, TestContext.CancellationToken);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        using var creation = JsonDocument.Parse(await created.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var root = $"/api/characters/{creation.RootElement.GetProperty("id").GetGuid()}";
        async Task Post(string suffix, object body)
        {
            using var response = await client.PostAsJsonAsync($"{root}/{suffix}", body, TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        async Task<JsonDocument> Read()
        {
            using var response = await client.GetAsync($"{root}/authored-advancement/build", TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        await Post("ability-generation", new { expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true });
        await Post("ability-scores", new { expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { constitution = 14, intelligence = 8 } });
        await Post("choices", new { expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = "test:character:authored/class", answers = new[] { "test:class:aurora" } });
        using var starting = await Read();
        starting.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(12);
        var entry = starting.RootElement.GetProperty("entries")[0].GetProperty("entryId").GetGuid();
        await Post("ability-scores", new { expectedRevision = 3, operationId = Guid.NewGuid(), inputs = new { intelligence = 8 } });
        await Post("authored-advancement/gains", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 4, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 2,
            newGains = new[] { new { attainedLevel = 2, method = "physical-roll", rawInput = 4 } }
        });
        using var before = await Read();
        var originalGain = before.RootElement.GetProperty("gains").EnumerateArray().Single(item => item.GetProperty("attainedLevel").GetInt32() == 2);
        var gainId = originalGain.GetProperty("gainId").GetGuid();
        var operation = Guid.NewGuid();
        var preview = new { operationId = operation, expectedRevision = 5, expectedContent = AuthoredTestPackExtensions.Content,
            gainId, method = "application-roll", rawInput = (int?)null };

        // act
        await Post("authored-advancement/gains/corrections/preview", preview);
        await Post("authored-advancement/gains/corrections/preview", preview);
        await Post($"authored-advancement/operations/{operation}/confirm",
            new { expectedRevision = 5, expectedContent = AuthoredTestPackExtensions.Content });

        // assert
        using var pending = await Read();
        var corrected = pending.RootElement.GetProperty("gains").EnumerateArray().Single(item => item.GetProperty("gainId").GetGuid() == gainId);
        corrected.GetProperty("state").GetString().Should().Be("pending");
        corrected.GetProperty("rawInput").GetInt32().Should().Be(7);
        corrected.GetProperty("acceptedBase").ValueKind.Should().Be(JsonValueKind.Null);
        corrected.GetProperty("modifierAtGain").ValueKind.Should().Be(JsonValueKind.Null);
        corrected.GetProperty("lastCorrectionOperationId").GetGuid().Should().Be(operation);
        pending.RootElement.GetProperty("hitPoints").ValueKind.Should().Be(JsonValueKind.Null);
        roller.Calls.Should().Be(1);
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var owner = host.Services.GetRequiredService<ICurrentUser>().UserId!.Value;
            var receipt = (await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
                .FindOperationAsync(creation.RootElement.GetProperty("id").GetGuid(), owner, operation, TestContext.CancellationToken))
                .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
            var payload = AuthoredGainCorrectionPayload.Deserialize(receipt.CapabilityPayload!);
            payload.Version.Should().Be(2);
            payload.ResolvedAcceptedBase.Should().BeNull();
            var forged = JsonNode.Parse(receipt.CapabilityPayload!)!;
            forged["resolvedAcceptedBase"] = 9;
            Action invalidBase = () => AuthoredGainCorrectionPayload.Deserialize(forged.ToJsonString());
            invalidBase.Should().Throw<JsonException>();
            forged["resolvedAcceptedBase"] = null;
            forged["version"] = 1;
            Action invalidV1 = () => AuthoredGainCorrectionPayload.Deserialize(forged.ToJsonString());
            invalidV1.Should().Throw<JsonException>();
            forged["version"] = 3;
            Action unknownVersion = () => AuthoredGainCorrectionPayload.Deserialize(forged.ToJsonString());
            unknownVersion.Should().Throw<JsonException>();
            forged["version"] = 2;
            forged["unexpected"] = true;
            Action unknownField = () => AuthoredGainCorrectionPayload.Deserialize(forged.ToJsonString());
            unknownField.Should().Throw<JsonException>();
            forged.AsObject().Remove("unexpected");
            forged.AsObject().Remove("before");
            Action missingBefore = () => AuthoredGainCorrectionPayload.Deserialize(forged.ToJsonString());
            missingBefore.Should().Throw<JsonException>();
            var duplicateVersion = receipt.CapabilityPayload!.Replace("\"version\":2", "\"version\":2,\"version\":2",
                StringComparison.Ordinal);
            duplicateVersion.Should().NotBe(receipt.CapabilityPayload);
            Action duplicate = () => AuthoredGainCorrectionPayload.Deserialize(duplicateVersion);
            duplicate.Should().Throw<JsonException>();
        }

        // act - restore and subsequently change the modifier
        await Post("ability-scores", new { expectedRevision = 6, operationId = Guid.NewGuid(), inputs = new { constitution = 14, intelligence = 8 } });
        using var resolved = await Read();
        resolved.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(21);
        var accepted = resolved.RootElement.GetProperty("gains").EnumerateArray().Single(item => item.GetProperty("gainId").GetGuid() == gainId);
        accepted.GetProperty("acceptedBase").GetInt32().Should().Be(9);
        accepted.GetProperty("modifierAtGain").GetInt32().Should().Be(2);
        await Post("ability-scores", new { expectedRevision = 7, operationId = Guid.NewGuid(), inputs = new { intelligence = 8 } });
        using var missing = await Read();
        missing.RootElement.GetProperty("hitPoints").ValueKind.Should().Be(JsonValueKind.Null);
        await Post("ability-scores", new { expectedRevision = 8, operationId = Guid.NewGuid(), inputs = new { constitution = 16, intelligence = 8 } });
        using var restored = await Read();
        restored.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(23);
        restored.RootElement.GetProperty("gains").EnumerateArray().Single(item => item.GetProperty("gainId").GetGuid() == gainId)
            .GetRawText().Should().Be(accepted.GetRawText());
        await Post("authored-advancement/gains", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 9, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 1, newGains = Array.Empty<object>()
        });
        using var lowered = await Read();
        lowered.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(13);
        await Post("authored-advancement/gains", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 10, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 2, newGains = Array.Empty<object>()
        });
        using var raised = await Read();
        raised.RootElement.GetProperty("hitPoints").GetInt32().Should().Be(23);
        raised.RootElement.GetProperty("gains").EnumerateArray().Single(item => item.GetProperty("gainId").GetGuid() == gainId)
            .GetRawText().Should().Be(accepted.GetRawText());
        roller.Calls.Should().Be(1);

        // act - retain a later source and a new entry after the correction receipt
        var laterSource = Guid.NewGuid();
        await Post("authored-advancement/gains/preview", new
        {
            operationId = laterSource, expectedRevision = 11, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 3,
            newGains = new[] { new { attainedLevel = 3, method = "application-roll", rawInput = (int?)null } }
        });
        await Post($"authored-advancement/operations/{laterSource}/confirm",
            new { expectedRevision = 11, expectedContent = AuthoredTestPackExtensions.Content });
        await Post("choices", new { expectedRevision = 12, operationId = Guid.NewGuid(),
            selectionId = "test:character:authored/class", answers = new[] { "test:class:umbra" } });
        await Post("choices", new { expectedRevision = 13, operationId = Guid.NewGuid(),
            selectionId = "test:character:authored/class", answers = new[] { "test:class:aurora" } });
        using var withLaterSources = await Read();
        withLaterSources.RootElement.GetProperty("gains").EnumerateArray()
            .Single(item => item.GetProperty("gainId").GetGuid() == gainId).GetRawText().Should().Be(accepted.GetRawText());
        withLaterSources.RootElement.GetProperty("entries").EnumerateArray()
            .Single(item => item.GetProperty("entryId").GetGuid() == entry)
            .GetProperty("sourcePreviewOperationIds").EnumerateArray().Select(item => item.GetGuid())
            .Should().ContainSingle().Which.Should().Be(laterSource);
        roller.Calls.Should().Be(2);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CorrectionScopesReconciliationToTarget_ThenOrdinaryEditResolvesSibling(bool modifierPresent)
    {
        // arrange
        await using var environment = new IntegrationTestEnvironment();
        var roller = new CountingRoller();
        var builder = new IntegrationHostBuilder().WithDriverAssemblies(typeof(Us02dPendingCorrectionTests).Assembly)
            .WithTestContext(TestContext).WithTestEnvironment(environment).WithAuthoredProgressionTestPack()
            .ConfigureServices(services =>
            {
                services.RemoveAll<IHitPointDieRoller>();
                services.AddSingleton<IHitPointDieRoller>(roller);
            });
        await builder.WithIsolatedApplicationStorageAsync(environment.DataDirectory, TestContext.CancellationToken);
        await using var host = builder.Build();
        using var client = host.CreateClient();
        using var created = await client.PostAsJsonAsync("/api/characters", new
        {
            name = "Two pending gains", rulesetId = "DND5E5", packId = AuthoredTestPackExtensions.Content.PackId,
            packVersion = AuthoredTestPackExtensions.Content.PackVersion,
            characterElementId = AuthoredTestPackExtensions.Content.CharacterElementId
        }, TestContext.CancellationToken);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        using var creation = JsonDocument.Parse(await created.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var id = creation.RootElement.GetProperty("id").GetGuid();
        var root = $"/api/characters/{id}";
        async Task Post(string suffix, object body)
        {
            using var response = await client.PostAsJsonAsync($"{root}/{suffix}", body, TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        async Task<JsonDocument> Read()
        {
            using var response = await client.GetAsync($"{root}/authored-advancement/build", TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        await Post("ability-generation", new { expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true });
        await Post("ability-scores", new { expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { constitution = 14, intelligence = 8 } });
        await Post("choices", new { expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = "test:character:authored/class", answers = new[] { "test:class:aurora" } });
        using var starting = await Read();
        var entry = starting.RootElement.GetProperty("entries")[0].GetProperty("entryId").GetGuid();
        await Post("ability-scores", new { expectedRevision = 3, operationId = Guid.NewGuid(), inputs = new { intelligence = 8 } });
        var source = Guid.NewGuid();
        await Post("authored-advancement/gains/preview", new
        {
            operationId = source, expectedRevision = 4, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 4, newGains = new object[]
            {
                new { attainedLevel = 2, method = "physical-roll", rawInput = (int?)4 },
                new { attainedLevel = 3, method = "application-roll", rawInput = (int?)null },
                new { attainedLevel = 4, method = "fixed", rawInput = (int?)6 }
            }
        });
        await Post($"authored-advancement/operations/{source}/confirm",
            new { expectedRevision = 4, expectedContent = AuthoredTestPackExtensions.Content });
        var owner = host.Services.GetRequiredService<ICurrentUser>().UserId!.Value;
        await using var scope = host.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ICharacterEditStore>();
        var sourceBefore = (await store.FindOperationAsync(id, owner, source, TestContext.CancellationToken))
            .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
        var db = scope.ServiceProvider.GetRequiredService<CharactersContext>();
        async Task<string> SourceRow()
        {
            return await db.Database.SqlQuery<string>(
                $"""SELECT json_array(hex(CAST(capability_payload AS BLOB)), capability_payload_digest, fingerprint, retained_as_evidence, lifecycle_state, revision, fingerprint_version, operation_origin, operation_kind, expected_revision) AS Value FROM character_edit_operations WHERE character_id = {id} AND operation_id = {source}""")
                .SingleAsync(TestContext.CancellationToken);
        }
        var sourceRow = await SourceRow();
        using (var row = JsonDocument.Parse(sourceRow))
        {
            row.RootElement[0].GetString().Should().Be(Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(sourceBefore.CapabilityPayload!)));
            row.RootElement[1].GetString().Should().Be(CharacterOperationPayload.Digest(sourceBefore.CapabilityPayload!));
            row.RootElement[2].GetString().Should().Be(sourceBefore.Fingerprint);
            row.RootElement[3].GetInt32().Should().Be(1);
            row.RootElement[4].GetString().Should().Be("Accepted");
            row.RootElement[5].GetInt64().Should().Be(5);
        }
        if (modifierPresent)
        {
            // This valid retained shape cannot be reached by an ordinary input edit:
            // that edit immediately reconciles both gains. Seed only this owned SQLite fixture.
            var json = await db.Database.SqlQuery<string>(
                $"SELECT composition AS Value FROM character_build WHERE character_id = {id}")
                .SingleAsync(TestContext.CancellationToken);
            var composition = JsonNode.Parse(json)!;
            composition["Facts"]!["Inputs"]!["constitution"] = 14;
            var seeded = composition.ToJsonString();
            await db.Database.ExecuteSqlAsync($"UPDATE character_build SET composition = {seeded} WHERE character_id = {id}",
                TestContext.CancellationToken);
        }
        using var before = await Read();
        var target = before.RootElement.GetProperty("gains").EnumerateArray().Single(item => item.GetProperty("attainedLevel").GetInt32() == 2);
        var sibling = before.RootElement.GetProperty("gains").EnumerateArray().Single(item => item.GetProperty("attainedLevel").GetInt32() == 3);
        var third = before.RootElement.GetProperty("gains").EnumerateArray().Single(item => item.GetProperty("attainedLevel").GetInt32() == 4);
        target.GetProperty("state").GetString().Should().Be("pending");
        sibling.GetProperty("state").GetString().Should().Be("pending");
        var targetId = target.GetProperty("gainId").GetGuid();
        var siblingId = sibling.GetProperty("gainId").GetGuid();
        var thirdId = third.GetProperty("gainId").GetGuid();
        var forgedId = Guid.NewGuid();
        await Post("authored-advancement/gains/corrections/preview", new
        {
            operationId = forgedId, expectedRevision = 5, expectedContent = AuthoredTestPackExtensions.Content,
            gainId = targetId, method = "application-roll", rawInput = (int?)null
        });
        var prepared = (await store.FindOperationAsync(id, owner, forgedId, TestContext.CancellationToken))
            .Should().BeOfType<CharacterPreviewOperation>().Subject;
        var forgedRequest = new CharacterEditOperationRequest(forgedId, prepared.OperationKind,
            AuthoredTestPackExtensions.Content, 5, prepared.Fingerprint);
        var state = (await store.ReadAsync(id, owner, TestContext.CancellationToken))!;
        var originalComposition = JsonSerializer.Serialize((CharacterComposition)state.Character.Build!.Composition);
        var rulesets = scope.ServiceProvider.GetRequiredService<CharacterRulesets>();
        var ruleset = rulesets.GetRequired("DND5E5");
        var resolver = scope.ServiceProvider.GetRequiredService<IPersistedCompositionContentValidatorResolver>();
        var key = ((IRequiredCompositionContentValidation)ruleset).RequiredValidatorFor(AuthoredTestPackExtensions.Content)!;
        var provider = (AuthoredAdvancementCapabilityProvider)resolver.ResolveRequired(key, ruleset.CompositionType);
        var rules = scope.ServiceProvider.GetRequiredService<ICharacterBuildPolicyResolver>()
            .ValidatePinnedState("DND5E5", key.Content, state.Character.Build.Composition);
        Task<Character> ApplyMismatch(Character character, string payload, EditAcceptanceCandidate acceptance, CancellationToken _)
        {
            character.EnsureNavigation("concept", acceptance);
            var altered = AuthoredGainCorrectionPayload.Deserialize(payload) with { ResolvedRawInput = 8 };
            character.ApplyCompositionEdit(rules, provider, altered, acceptance, provider);
            return Task.FromResult(character);
        }

        // act - the actual transaction must reject a candidate that disagrees with its saved preview
        Func<Task> mismatch = async () => await store.ConfirmPreviewAsync(state.Character, owner, forgedRequest,
            ApplyMismatch, TestContext.CancellationToken);
        await mismatch.Should().ThrowAsync<InvalidSavedBuildCompositionException>();
        var afterMismatch = (await store.ReadAsync(id, owner, TestContext.CancellationToken))!;
        afterMismatch.Revision.Should().Be(5);
        JsonSerializer.Serialize((CharacterComposition)afterMismatch.Character.Build!.Composition).Should().Be(originalComposition);
        (await store.FindOperationAsync(id, owner, forgedId, TestContext.CancellationToken)).Should().Be(prepared);
        (await SourceRow()).Should().Be(sourceRow);

        // act - interrupt after the build update but before the matching receipt update
        var options = new DbContextOptionsBuilder<CharactersContext>()
            .UseSqlite($"Data Source={Path.Combine(environment.DataDirectory, "characters.db")};Pooling=False").Options;
        var faultedStore = new CharacterEditStore(new ReceiptFailureFactory(options), rulesets, resolver,
            NullLogger<CharacterEditStore>.Instance);
        Task<Character> ApplySaved(Character character, string payload, EditAcceptanceCandidate acceptance, CancellationToken _)
        {
            character.EnsureNavigation("concept", acceptance);
            character.ApplyCompositionEdit(rules, provider, AuthoredGainCorrectionPayload.Deserialize(payload), acceptance, provider);
            return Task.FromResult(character);
        }
        Func<Task> interrupted = async () => await faultedStore.ConfirmPreviewAsync(afterMismatch.Character, owner,
            forgedRequest, ApplySaved, TestContext.CancellationToken);
        await interrupted.Should().ThrowAsync<IOException>().WithMessage("pending receipt update interrupted");
        var afterInterruption = (await store.ReadAsync(id, owner, TestContext.CancellationToken))!;
        afterInterruption.Revision.Should().Be(5);
        JsonSerializer.Serialize((CharacterComposition)afterInterruption.Character.Build!.Composition).Should().Be(originalComposition);
        (await store.FindOperationAsync(id, owner, forgedId, TestContext.CancellationToken)).Should().Be(prepared);
        (await SourceRow()).Should().Be(sourceRow);
        // Retry the same saved preview; no new operation identity or roll is needed.
        await Post($"authored-advancement/operations/{forgedId}/confirm",
            new { expectedRevision = 5, expectedContent = AuthoredTestPackExtensions.Content });
        var retried = (await store.FindOperationAsync(id, owner, forgedId, TestContext.CancellationToken))
            .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
        retried.AcceptedRevision.Should().Be(6);
        retried.CapabilityPayload.Should().Be(prepared.CapabilityPayload);
        roller.Calls.Should().Be(2);
        (await SourceRow()).Should().Be(sourceRow);

        var correction = Guid.NewGuid();
        var request = new { operationId = correction, expectedRevision = 6, expectedContent = AuthoredTestPackExtensions.Content,
            gainId = targetId, method = "fixed", rawInput = (int?)6 };

        // act
        await Post("authored-advancement/gains/corrections", request);
        await Post("authored-advancement/gains/corrections", request);

        // assert
        using var corrected = await Read();
        corrected.RootElement.GetProperty("revision").GetInt64().Should().Be(7);
        var targetAfter = corrected.RootElement.GetProperty("gains").EnumerateArray().Single(item => item.GetProperty("gainId").GetGuid() == targetId);
        targetAfter.GetProperty("state").GetString().Should().Be(modifierPresent ? "accepted" : "pending");
        targetAfter.GetProperty("lastCorrectionOperationId").GetGuid().Should().Be(correction);
        corrected.RootElement.GetProperty("gains").EnumerateArray().Single(item => item.GetProperty("gainId").GetGuid() == siblingId)
            .GetRawText().Should().Be(sibling.GetRawText());
        corrected.RootElement.GetProperty("gains").EnumerateArray().Single(item => item.GetProperty("gainId").GetGuid() == thirdId)
            .GetRawText().Should().Be(third.GetRawText());
        var sourceAfter = (await store.FindOperationAsync(id, owner, source, TestContext.CancellationToken))
            .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
        sourceAfter.Should().Be(sourceBefore);
        (await SourceRow()).Should().Be(sourceRow);

        var nextRevision = 7;
        if (!modifierPresent)
        {
            // act - repeatedly correct the same still-pending item without changing its sibling or source
            var firstCorrection = await store.FindOperationAsync(id, owner, correction, TestContext.CancellationToken);
            var physical = Guid.NewGuid();
            await Post("authored-advancement/gains/corrections", new
            {
                operationId = physical, expectedRevision = nextRevision++, expectedContent = AuthoredTestPackExtensions.Content,
                gainId = targetId, method = "physical-roll", rawInput = (int?)5
            });
            (await SourceRow()).Should().Be(sourceRow);
            var generated = Guid.NewGuid();
            await Post("authored-advancement/gains/corrections/preview", new
            {
                operationId = generated, expectedRevision = nextRevision, expectedContent = AuthoredTestPackExtensions.Content,
                gainId = targetId, method = "application-roll", rawInput = (int?)null
            });
            using (var preConfirm = await Read())
            {
                var preConfirmTarget = preConfirm.RootElement.GetProperty("gains").EnumerateArray()
                    .Single(item => item.GetProperty("gainId").GetGuid() == targetId);
                preConfirmTarget.GetProperty("kind").GetString().Should().Be("physical-roll");
                preConfirmTarget.GetProperty("rawInput").GetInt32().Should().Be(5);
            }
            await Post($"authored-advancement/operations/{generated}/confirm",
                new { expectedRevision = nextRevision++, expectedContent = AuthoredTestPackExtensions.Content });
            (await SourceRow()).Should().Be(sourceRow);
            using (var generatedBuild = await Read())
            {
                var generatedTarget = generatedBuild.RootElement.GetProperty("gains").EnumerateArray()
                    .Single(item => item.GetProperty("gainId").GetGuid() == targetId);
                generatedTarget.GetProperty("kind").GetString().Should().Be("application-roll");
                generatedTarget.GetProperty("rawInput").GetInt32().Should().Be(7);
                generatedTarget.GetProperty("lastCorrectionOperationId").GetGuid().Should().Be(generated);
                generatedBuild.RootElement.GetProperty("gains").EnumerateArray()
                    .Single(item => item.GetProperty("gainId").GetGuid() == siblingId).GetRawText()
                    .Should().Be(sibling.GetRawText());
            }
            await Post("authored-advancement/gains/corrections", new
            {
                operationId = Guid.NewGuid(), expectedRevision = nextRevision++, expectedContent = AuthoredTestPackExtensions.Content,
                gainId = targetId, method = "fixed", rawInput = (int?)6
            });
            (await SourceRow()).Should().Be(sourceRow);
            // Correct the original generated source item, then the original fixed item.
            await Post("authored-advancement/gains/corrections", new
            {
                operationId = Guid.NewGuid(), expectedRevision = nextRevision++, expectedContent = AuthoredTestPackExtensions.Content,
                gainId = siblingId, method = "physical-roll", rawInput = (int?)3
            });
            (await SourceRow()).Should().Be(sourceRow);
            var thirdCorrection = Guid.NewGuid();
            await Post("authored-advancement/gains/corrections/preview", new
            {
                operationId = thirdCorrection, expectedRevision = nextRevision, expectedContent = AuthoredTestPackExtensions.Content,
                gainId = thirdId, method = "application-roll", rawInput = (int?)null
            });
            await Post($"authored-advancement/operations/{thirdCorrection}/confirm",
                new { expectedRevision = nextRevision++, expectedContent = AuthoredTestPackExtensions.Content });
            (await SourceRow()).Should().Be(sourceRow);
            using (var allCorrected = await Read())
            {
                var correctedSibling = allCorrected.RootElement.GetProperty("gains").EnumerateArray()
                    .Single(item => item.GetProperty("gainId").GetGuid() == siblingId);
                correctedSibling.GetProperty("kind").GetString().Should().Be("physical-roll");
                correctedSibling.GetProperty("rawInput").GetInt32().Should().Be(3);
                var correctedThird = allCorrected.RootElement.GetProperty("gains").EnumerateArray()
                    .Single(item => item.GetProperty("gainId").GetGuid() == thirdId);
                correctedThird.GetProperty("state").GetString().Should().Be("pending");
                correctedThird.GetProperty("kind").GetString().Should().Be("application-roll");
                correctedThird.GetProperty("lastCorrectionOperationId").GetGuid().Should().Be(thirdCorrection);
            }
            (await store.FindOperationAsync(id, owner, correction, TestContext.CancellationToken)).Should().Be(firstCorrection);
            (await SourceRow()).Should().Be(sourceRow);
        }

        // act - the ordinary edit must retain bulk reconciliation
        await Post("ability-scores", new { expectedRevision = nextRevision++, operationId = Guid.NewGuid(), inputs = new { constitution = 14, intelligence = 8 } });
        using var resolved = await Read();
        (await SourceRow()).Should().Be(sourceRow);
        var resolvedTarget = resolved.RootElement.GetProperty("gains").EnumerateArray().Single(item => item.GetProperty("gainId").GetGuid() == targetId);
        var resolvedSibling = resolved.RootElement.GetProperty("gains").EnumerateArray().Single(item => item.GetProperty("gainId").GetGuid() == siblingId);
        resolvedTarget.GetProperty("acceptedBase").GetInt32().Should().Be(8);
        resolvedSibling.GetProperty("acceptedBase").GetInt32().Should().Be(modifierPresent ? 9 : 5);
        resolvedSibling.GetProperty("modifierAtGain").GetInt32().Should().Be(2);
        resolved.RootElement.GetProperty("gains").EnumerateArray().Single(item => item.GetProperty("gainId").GetGuid() == thirdId)
            .GetProperty("acceptedBase").GetInt32().Should().Be(modifierPresent ? 8 : 9);
        if (modifierPresent)
        {
            resolvedTarget.GetRawText().Should().Be(targetAfter.GetRawText());
        }
        await Post("ability-scores", new { expectedRevision = nextRevision, operationId = Guid.NewGuid(), inputs = new { constitution = 14, intelligence = 8 } });
        using var repeated = await Read();
        repeated.RootElement.GetProperty("gains").EnumerateArray().Single(item => item.GetProperty("gainId").GetGuid() == siblingId)
            .GetRawText().Should().Be(resolvedSibling.GetRawText());
        (await store.FindOperationAsync(id, owner, source, TestContext.CancellationToken)).Should().Be(sourceBefore);
        (await SourceRow()).Should().Be(sourceRow);
        roller.Calls.Should().Be(modifierPresent ? 2 : 4);

        // act - corrupt only this disposable fixture's retained source, then attempt an owner-scoped read
        var savedBuild = await db.Database.SqlQuery<string>(
            $"SELECT json_array(revision, composition) AS Value FROM character_build WHERE character_id = {id}")
            .SingleAsync(TestContext.CancellationToken);
        if (modifierPresent)
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE character_edit_operations SET capability_payload = capability_payload || ' ' WHERE character_id = {id} AND operation_id = {source}",
                TestContext.CancellationToken);
        }
        else
        {
            var forgedFingerprint = new string('0', 64);
            await db.Database.ExecuteSqlAsync(
                $"UPDATE character_edit_operations SET fingerprint = {forgedFingerprint} WHERE character_id = {id} AND operation_id = {source}",
                TestContext.CancellationToken);
        }
        using var rejectedRead = await client.GetAsync($"{root}/authored-advancement/build", TestContext.CancellationToken);

        // assert - invalid retained evidence is visible and cannot silently rewrite the Character
        rejectedRead.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await db.Database.SqlQuery<string>(
            $"SELECT json_array(revision, composition) AS Value FROM character_build WHERE character_id = {id}")
            .SingleAsync(TestContext.CancellationToken)).Should().Be(savedBuild);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ModifierEditAfterPendingPreview_MakesOriginalCorrectionStale(bool modifierInitiallyPresent)
    {
        // arrange
        await using var environment = new IntegrationTestEnvironment();
        var roller = new CountingRoller();
        var builder = new IntegrationHostBuilder().WithDriverAssemblies(typeof(Us02dPendingCorrectionTests).Assembly)
            .WithTestContext(TestContext).WithTestEnvironment(environment).WithAuthoredProgressionTestPack()
            .ConfigureServices(services =>
            {
                services.RemoveAll<IHitPointDieRoller>();
                services.AddSingleton<IHitPointDieRoller>(roller);
            });
        await builder.WithIsolatedApplicationStorageAsync(environment.DataDirectory, TestContext.CancellationToken);
        await using var host = builder.Build();
        using var client = host.CreateClient();
        using var created = await client.PostAsJsonAsync("/api/characters", new
        {
            name = "Stale pending preview", rulesetId = "DND5E5", packId = AuthoredTestPackExtensions.Content.PackId,
            packVersion = AuthoredTestPackExtensions.Content.PackVersion,
            characterElementId = AuthoredTestPackExtensions.Content.CharacterElementId
        }, TestContext.CancellationToken);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        using var creation = JsonDocument.Parse(await created.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var id = creation.RootElement.GetProperty("id").GetGuid();
        var root = $"/api/characters/{id}";
        async Task Post(string suffix, object body)
        {
            using var response = await client.PostAsJsonAsync($"{root}/{suffix}", body, TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        async Task<JsonDocument> Read()
        {
            using var response = await client.GetAsync($"{root}/authored-advancement/build", TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        await Post("ability-generation", new { expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true });
        await Post("ability-scores", new { expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { constitution = 14, intelligence = 8 } });
        await Post("choices", new { expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = "test:character:authored/class", answers = new[] { "test:class:aurora" } });
        using var starting = await Read();
        var entry = starting.RootElement.GetProperty("entries")[0].GetProperty("entryId").GetGuid();
        await Post("ability-scores", new { expectedRevision = 3, operationId = Guid.NewGuid(), inputs = new { intelligence = 8 } });
        await Post("authored-advancement/gains", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 4, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 2,
            newGains = new[] { new { attainedLevel = 2, method = "physical-roll", rawInput = 4 } }
        });
        await using var scope = host.Services.CreateAsyncScope();
        if (modifierInitiallyPresent)
        {
            // Seed the valid pending-with-modifier shape without triggering ordinary reconciliation.
            var db = scope.ServiceProvider.GetRequiredService<CharactersContext>();
            var json = await db.Database.SqlQuery<string>(
                $"SELECT composition AS Value FROM character_build WHERE character_id = {id}")
                .SingleAsync(TestContext.CancellationToken);
            var composition = JsonNode.Parse(json)!;
            composition["Facts"]!["Inputs"]!["constitution"] = 14;
            var seeded = composition.ToJsonString();
            await db.Database.ExecuteSqlAsync($"UPDATE character_build SET composition = {seeded} WHERE character_id = {id}",
                TestContext.CancellationToken);
        }
        using var before = await Read();
        var gainId = before.RootElement.GetProperty("gains").EnumerateArray()
            .Single(item => item.GetProperty("attainedLevel").GetInt32() == 2).GetProperty("gainId").GetGuid();
        var operation = Guid.NewGuid();
        await Post("authored-advancement/gains/corrections/preview", new
        {
            operationId = operation, expectedRevision = 5, expectedContent = AuthoredTestPackExtensions.Content,
            gainId, method = "application-roll", rawInput = (int?)null
        });

        // act - the competing edit appears or removes the modifier, then confirmation uses the old revision
        object inputs = modifierInitiallyPresent ? new { intelligence = 8 } : new { constitution = 14, intelligence = 8 };
        await Post("ability-scores", new { expectedRevision = 5, operationId = Guid.NewGuid(), inputs });
        using var afterEdit = await Read();
        var savedGain = afterEdit.RootElement.GetProperty("gains").EnumerateArray()
            .Single(item => item.GetProperty("gainId").GetGuid() == gainId).GetRawText();
        await Post($"authored-advancement/operations/{operation}/confirm",
            new { expectedRevision = 5, expectedContent = AuthoredTestPackExtensions.Content });

        // assert
        using var afterConfirm = await Read();
        afterConfirm.RootElement.GetProperty("revision").GetInt64().Should().Be(6);
        var gain = afterConfirm.RootElement.GetProperty("gains").EnumerateArray()
            .Single(item => item.GetProperty("gainId").GetGuid() == gainId);
        gain.GetRawText().Should().Be(savedGain);
        gain.GetProperty("kind").GetString().Should().Be("physical-roll");
        gain.GetProperty("rawInput").GetInt32().Should().Be(4);
        gain.GetProperty("state").GetString().Should().Be(modifierInitiallyPresent ? "pending" : "accepted");
        var owner = host.Services.GetRequiredService<ICurrentUser>().UserId!.Value;
        var receipt = await scope.ServiceProvider.GetRequiredService<ICharacterEditStore>()
            .FindOperationAsync(id, owner, operation, TestContext.CancellationToken);
        receipt.Should().BeOfType<CharacterPreviewOperation>().Which.LifecycleState
            .Should().Be(CharacterEditOperationLifecycle.PreviewStale);
        roller.Calls.Should().Be(1);
    }

    private sealed class CountingRoller : IHitPointDieRoller
    {
        public int Calls { get; private set; }

        public int Roll(int dieSize)
        {
            dieSize.Should().Be(10);
            Calls++;
            return 7;
        }
    }

    private sealed class ReceiptFailureFactory(DbContextOptions<CharactersContext> options) : IDbContextFactory<CharactersContext>
    {
        public CharactersContext CreateDbContext()
        {
            var builder = new DbContextOptionsBuilder<CharactersContext>(options);
            builder.AddInterceptors(new ReceiptFailure());
            return new CharactersContext(builder.Options);
        }
    }

    private sealed class ReceiptFailure : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("character_edit_operations", StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("pending receipt update interrupted");
            }
            return ValueTask.FromResult(result);
        }
    }
}

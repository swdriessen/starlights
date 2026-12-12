using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Platform.Hosting;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class Us02dLegacyMultiEntryTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public async Task PendingCorrection_ConvertsAllRetainedEntriesAndPreservesSources(int version)
    {
        // arrange - both class entries and their generated sources use the production API
        await using var environment = new IntegrationTestEnvironment();
        var roller = new FixedRoller();
        var builder = new IntegrationHostBuilder().WithDriverAssemblies(typeof(Us02dLegacyMultiEntryTests).Assembly)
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
            name = "Legacy multi-entry", rulesetId = "DND5E5", packId = AuthoredTestPackExtensions.Content.PackId,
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
        await Post("ability-scores", new { expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { } });
        await Post("choices", new { expectedRevision = 2, operationId = Guid.NewGuid(),
            selectionId = "test:character:authored/class", answers = new[] { "test:class:aurora" } });
        using var auroraBuild = await Read();
        var aurora = auroraBuild.RootElement.GetProperty("entries")[0].GetProperty("entryId").GetGuid();
        var sourceA = Guid.NewGuid();
        await Post("authored-advancement/gains/preview", new
        {
            operationId = sourceA, expectedRevision = 3, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = aurora, targetLevel = 2,
            newGains = new[] { new { attainedLevel = 2, method = "application-roll", rawInput = (int?)null } }
        });
        await Post($"authored-advancement/operations/{sourceA}/confirm",
            new { expectedRevision = 3, expectedContent = AuthoredTestPackExtensions.Content });
        await Post("choices", new { expectedRevision = 4, operationId = Guid.NewGuid(),
            selectionId = "test:character:authored/class", answers = new[] { "test:class:umbra" } });
        using var umbraBuild = await Read();
        var umbra = umbraBuild.RootElement.GetProperty("entries").EnumerateArray()
            .Single(item => item.GetProperty("classElementId").GetString() == "test:class:umbra")
            .GetProperty("entryId").GetGuid();
        var sourceB = Guid.NewGuid();
        await Post("authored-advancement/gains/preview", new
        {
            operationId = sourceB, expectedRevision = 5, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = umbra, targetLevel = 2,
            newGains = new[] { new { attainedLevel = 2, method = "application-roll", rawInput = (int?)null } }
        });
        await Post($"authored-advancement/operations/{sourceB}/confirm",
            new { expectedRevision = 5, expectedContent = AuthoredTestPackExtensions.Content });
        await Post("choices", new { expectedRevision = 6, operationId = Guid.NewGuid(),
            selectionId = "test:character:authored/class", answers = new[] { "test:class:aurora" } });

        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CharactersContext>();
        var store = scope.ServiceProvider.GetRequiredService<ICharacterEditStore>();
        var owner = host.Services.GetRequiredService<ICurrentUser>().UserId!.Value;
        async Task<string> BuildRow()
        {
            return await db.Database.SqlQuery<string>(
                $"SELECT json_array(revision, composition) AS Value FROM character_build WHERE character_id = {id}")
                .SingleAsync(TestContext.CancellationToken);
        }
        async Task<string> SourceRow(Guid source)
        {
            return await db.Database.SqlQuery<string>(
                $"""SELECT json_array(hex(CAST(capability_payload AS BLOB)), capability_payload_digest, fingerprint, retained_as_evidence, lifecycle_state, revision, fingerprint_version, operation_origin, operation_kind, expected_revision) AS Value FROM character_edit_operations WHERE character_id = {id} AND operation_id = {source}""")
                .SingleAsync(TestContext.CancellationToken);
        }
        var compositionText = await db.Database.SqlQuery<string>(
            $"SELECT composition AS Value FROM character_build WHERE character_id = {id}")
            .SingleAsync(TestContext.CancellationToken);
        var composition = JsonNode.Parse(compositionText)!;
        var facts = composition["Facts"]!["AuthoredAdvancement"]!;
        facts["Version"]!.GetValue<int>().Should().Be(1);
        var originalGains = facts["Gains"]!.AsArray().ToDictionary(
            item => item!["GainId"]!.GetValue<Guid>(), item => item!.ToJsonString());
        var originalEntries = facts["Entries"]!.AsArray().ToDictionary(
            item => item!["EntryId"]!.GetValue<Guid>(), item => item!.DeepClone());
        originalEntries.Should().HaveCount(2);
        if (version == 2)
        {
            // Construct a valid v2 legacy baseline for this disposable fixture.
            // The simple test pack's selection belongs directly to its root.
            facts["Version"] = 2;
            foreach (var item in facts["Entries"]!.AsArray())
            {
                var entryId = item!["EntryId"]!.GetValue<Guid>();
                var starting = facts["Gains"]!.AsArray().Single(gain =>
                    gain!["EntryId"]!.GetValue<Guid>() == entryId && gain["Kind"]!.GetValue<string>() == "automatic-starting")!;
                item["ownerEvidence"] = new JsonObject
                {
                    ["kind"] = "legacy-validation-baseline",
                    ["version"] = 1,
                    ["rootElementId"] = AuthoredTestPackExtensions.Content.CharacterElementId,
                    ["edges"] = new JsonArray(),
                    ["decisionRuleId"] = "class",
                    ["grantId"] = starting["GrantId"]!.GetValue<string>(),
                    ["grantTargetElementId"] = starting["ElementId"]!.GetValue<string>()
                };
                originalEntries[entryId] = item.DeepClone();
            }
            var legacy = composition.ToJsonString();
            await db.Database.ExecuteSqlAsync($"UPDATE character_build SET composition = {legacy} WHERE character_id = {id}",
                TestContext.CancellationToken);
        }
        var before = await BuildRow();
        var rowA = await SourceRow(sourceA);
        var rowB = await SourceRow(sourceB);
        using var projection = await Read();
        var target = projection.RootElement.GetProperty("gains").EnumerateArray()
            .Single(item => item.GetProperty("entryId").GetGuid() == aurora && item.GetProperty("attainedLevel").GetInt32() == 2);
        target.GetProperty("state").GetString().Should().Be("pending");
        var targetId = target.GetProperty("gainId").GetGuid();
        (await store.ReadAsync(id, owner, TestContext.CancellationToken)).Should().NotBeNull();
        (await store.ReadAsync(id, Guid.NewGuid(), TestContext.CancellationToken)).Should().BeNull();
        (await BuildRow()).Should().Be(before, "legacy reads must not write");

        // act - use the real owner-scoped correction and confirmation transaction
        var correction = Guid.NewGuid();
        await Post("authored-advancement/gains/corrections/preview", new
        {
            operationId = correction, expectedRevision = 7, expectedContent = AuthoredTestPackExtensions.Content,
            gainId = targetId, method = "application-roll", rawInput = (int?)null
        });
        var competitor = Guid.NewGuid();
        await Post("authored-advancement/gains/corrections/preview", new
        {
            operationId = competitor, expectedRevision = 7, expectedContent = AuthoredTestPackExtensions.Content,
            gainId = targetId, method = "application-roll", rawInput = (int?)null
        });
        var preview = (await store.FindOperationAsync(id, owner, correction, TestContext.CancellationToken))
            .Should().BeOfType<CharacterPreviewOperation>().Subject;
        var previewRow = await SourceRow(correction);
        var savedPreviewPayload = AuthoredGainCorrectionPayload.Deserialize(preview.CapabilityPayload!);
        var badPreview = (version == 1
            ? savedPreviewPayload with { OwnerId = Guid.NewGuid() }
            : savedPreviewPayload with { SourcePreviewSets = savedPreviewPayload.SourcePreviewSets.Skip(1).ToArray() }).Serialize();
        var badPreviewDigest = CharacterOperationPayload.Digest(badPreview);
        await db.Database.ExecuteSqlAsync(
            $"UPDATE character_edit_operations SET capability_payload = {badPreview}, capability_payload_digest = {badPreviewDigest} WHERE character_id = {id} AND operation_id = {correction}",
            TestContext.CancellationToken);
        var badPreviewRow = await SourceRow(correction);
        using (var refused = await client.PostAsJsonAsync($"{root}/authored-advancement/operations/{correction}/confirm",
            new { expectedRevision = 7, expectedContent = AuthoredTestPackExtensions.Content }, TestContext.CancellationToken))
        {
            refused.StatusCode.Should().Be(HttpStatusCode.Conflict,
                await refused.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        (await BuildRow()).Should().Be(before);
        (await SourceRow(sourceA)).Should().Be(rowA);
        (await SourceRow(sourceB)).Should().Be(rowB);
        (await SourceRow(correction)).Should().Be(badPreviewRow);
        var savedPreviewBytes = preview.CapabilityPayload!;
        var savedPreviewDigest = CharacterOperationPayload.Digest(savedPreviewBytes);
        await db.Database.ExecuteSqlAsync(
            $"UPDATE character_edit_operations SET capability_payload = {savedPreviewBytes}, capability_payload_digest = {savedPreviewDigest} WHERE character_id = {id} AND operation_id = {correction}",
            TestContext.CancellationToken);
        (await SourceRow(correction)).Should().Be(previewRow);
        var state = (await store.ReadAsync(id, owner, TestContext.CancellationToken))!;
        var ruleset = scope.ServiceProvider.GetRequiredService<CharacterRulesets>().GetRequired("DND5E5");
        var key = ((IRequiredCompositionContentValidation)ruleset).RequiredValidatorFor(AuthoredTestPackExtensions.Content)!;
        var resolver = scope.ServiceProvider.GetRequiredService<IPersistedCompositionContentValidatorResolver>();
        var provider = (AuthoredAdvancementCapabilityProvider)resolver.ResolveRequired(key, ruleset.CompositionType);
        var rules = scope.ServiceProvider.GetRequiredService<ICharacterBuildPolicyResolver>()
            .ValidatePinnedState("DND5E5", key.Content, state.Character.Build!.Composition);
        var request = new CharacterEditOperationRequest(correction, preview.OperationKind,
            AuthoredTestPackExtensions.Content, 7, preview.Fingerprint);
        Task<Character> ApplyMissingSource(Character character, string payload, EditAcceptanceCandidate acceptance, CancellationToken _)
        {
            character.EnsureNavigation("concept", acceptance);
            var savedPayload = AuthoredGainCorrectionPayload.Deserialize(payload);
            var altered = savedPayload with { SourcePreviewSets = savedPayload.SourcePreviewSets.Skip(1).ToArray() };
            character.ApplyCompositionEdit(rules, provider, altered, acceptance, provider);
            return Task.FromResult(character);
        }
        Func<Task> malformed = async () => await store.ConfirmPreviewAsync(state.Character, owner, request,
            ApplyMissingSource, TestContext.CancellationToken);
        await malformed.Should().ThrowAsync<InvalidSavedBuildCompositionException>();
        (await BuildRow()).Should().Be(before);
        (await SourceRow(sourceA)).Should().Be(rowA);
        (await SourceRow(sourceB)).Should().Be(rowB);
        (await SourceRow(correction)).Should().Be(previewRow);

        await Post($"authored-advancement/operations/{correction}/confirm",
            new { expectedRevision = 7, expectedContent = AuthoredTestPackExtensions.Content });
        await Post($"authored-advancement/operations/{competitor}/confirm",
            new { expectedRevision = 7, expectedContent = AuthoredTestPackExtensions.Content });
        (await store.FindOperationAsync(id, owner, competitor, TestContext.CancellationToken))
            .Should().BeOfType<CharacterPreviewOperation>().Which.LifecycleState
            .Should().Be(CharacterEditOperationLifecycle.PreviewStale);

        // assert - all retained entries convert together and both source rows remain exact
        using var reopened = await Read();
        reopened.RootElement.GetProperty("revision").GetInt64().Should().Be(8);
        var persisted = (await store.ReadAsync(id, owner, TestContext.CancellationToken))!;
        var saved = JsonNode.Parse(JsonSerializer.Serialize((CharacterComposition)persisted.Character.Build!.Composition))!;
        var converted = saved["Facts"]!["AuthoredAdvancement"]!;
        converted["Version"]!.GetValue<int>().Should().Be(3);
        foreach (var item in converted["Gains"]!.AsArray())
        {
            var gainId = item!["GainId"]!.GetValue<Guid>();
            if (gainId != targetId)
            {
                item.ToJsonString().Should().Be(originalGains[gainId]);
            }
            else
            {
                item["State"]!.GetValue<string>().Should().Be("pending");
                item["lastCorrectionOperationId"]!.GetValue<Guid>().Should().Be(correction);
            }
        }
        var entries = converted["Entries"]!.AsArray().ToDictionary(
            item => item!["EntryId"]!.GetValue<Guid>(), item => item!);
        entries.Keys.Should().BeEquivalentTo(originalEntries.Keys);
        foreach (var (entryId, item) in entries)
        {
            var original = originalEntries[entryId];
            foreach (var property in new[] { "EntryId", "ClassElementId", "SelectionId", "Level", "Active" })
            {
                item[property]!.ToJsonString().Should().Be(original[property]!.ToJsonString());
            }
            var evidence = item["ownerEvidence"]!;
            evidence["rootElementId"]!.GetValue<string>().Should().Be(AuthoredTestPackExtensions.Content.CharacterElementId);
            evidence["decisionRuleId"]!.GetValue<string>().Should().Be("class");
            evidence["edges"]!.AsArray().Should().BeEmpty();
            var starting = converted["Gains"]!.AsArray().Single(gain =>
                gain!["EntryId"]!.GetValue<Guid>() == entryId && gain["Kind"]!.GetValue<string>() == "automatic-starting")!;
            evidence["grantId"]!.GetValue<string>().Should().Be(starting["GrantId"]!.GetValue<string>());
            evidence["grantTargetElementId"]!.GetValue<string>().Should().Be(starting["ElementId"]!.GetValue<string>());
            if (version == 2)
            {
                evidence.ToJsonString().Should().Be(original["ownerEvidence"]!.ToJsonString());
            }
            else
            {
                evidence["kind"]!.GetValue<string>().Should().Be("legacy-validation-baseline");
            }
            item["sourcePreviewOperationIds"]!.AsArray().Select(value => value!.GetValue<Guid>())
                .Should().Equal(entryId == aurora ? sourceA : sourceB);
        }
        (await SourceRow(sourceA)).Should().Be(rowA);
        (await SourceRow(sourceB)).Should().Be(rowB);
        roller.Calls.Should().Be(4);

        // act - change receipt identity while keeping a matching payload digest in this owned fixture
        var accepted = (await store.FindOperationAsync(id, owner, correction, TestContext.CancellationToken))
            .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
        var payload = AuthoredGainCorrectionPayload.Deserialize(accepted.CapabilityPayload!);
        var forged = (version == 1
            ? payload with { OwnerId = Guid.NewGuid() }
            : payload with { OperationId = Guid.NewGuid() }).Serialize();
        var digest = CharacterOperationPayload.Digest(forged);
        var savedBuild = await BuildRow();
        await db.Database.ExecuteSqlAsync(
            $"UPDATE character_edit_operations SET capability_payload = {forged}, capability_payload_digest = {digest} WHERE character_id = {id} AND operation_id = {correction}",
            TestContext.CancellationToken);
        var forgedRow = await SourceRow(correction);
        using var rejected = await client.GetAsync($"{root}/authored-advancement/build", TestContext.CancellationToken);

        // assert - identity is authoritative even when the stored digest matches
        rejected.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await BuildRow()).Should().Be(savedBuild);
        (await SourceRow(correction)).Should().Be(forgedRow);
        (await SourceRow(sourceA)).Should().Be(rowA);
        (await SourceRow(sourceB)).Should().Be(rowB);

        // act - restore the disposable receipt, then retain a real v1 accepted correction through down/up and dormancy
        var originalPayload = accepted.CapabilityPayload!;
        var originalDigest = accepted.CapabilityPayloadDigest!;
        await db.Database.ExecuteSqlAsync(
            $"UPDATE character_edit_operations SET capability_payload = {originalPayload}, capability_payload_digest = {originalDigest} WHERE character_id = {id} AND operation_id = {correction}",
            TestContext.CancellationToken);
        await Post("ability-scores", new { expectedRevision = 8, operationId = Guid.NewGuid(), inputs = new { constitution = 14 } });
        var acceptedCorrection = Guid.NewGuid();
        await Post("authored-advancement/gains/corrections", new
        {
            operationId = acceptedCorrection, expectedRevision = 9, expectedContent = AuthoredTestPackExtensions.Content,
            gainId = targetId, method = "physical-roll", rawInput = (int?)4
        });
        var acceptedReceipt = (await store.FindOperationAsync(id, owner, acceptedCorrection, TestContext.CancellationToken))
            .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
        AuthoredGainCorrectionPayload.Deserialize(acceptedReceipt.CapabilityPayload!).Version.Should().Be(1);
        using var acceptedBuild = await Read();
        var acceptedGain = acceptedBuild.RootElement.GetProperty("gains").EnumerateArray()
            .Single(item => item.GetProperty("gainId").GetGuid() == targetId);
        acceptedGain.GetProperty("state").GetString().Should().Be("accepted");
        acceptedGain.GetProperty("acceptedBase").GetInt32().Should().Be(6);
        var acceptedGainJson = acceptedGain.GetRawText();
        await Post("authored-advancement/gains", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 10, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = aurora, targetLevel = 1, newGains = Array.Empty<object>()
        });
        using (var lowered = await Read())
        {
            lowered.RootElement.GetProperty("gains").EnumerateArray()
                .Single(item => item.GetProperty("gainId").GetGuid() == targetId).GetRawText().Should().Be(acceptedGainJson);
        }
        await Post("authored-advancement/gains", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 11, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = aurora, targetLevel = 2, newGains = Array.Empty<object>()
        });
        await Post("choices", new { expectedRevision = 12, operationId = Guid.NewGuid(),
            selectionId = "test:character:authored/class", answers = new[] { "test:class:umbra" } });
        using (var dormant = await Read())
        {
            dormant.RootElement.GetProperty("gains").EnumerateArray()
                .Single(item => item.GetProperty("gainId").GetGuid() == targetId).GetRawText().Should().Be(acceptedGainJson);
        }
        await Post("choices", new { expectedRevision = 13, operationId = Guid.NewGuid(),
            selectionId = "test:character:authored/class", answers = new[] { "test:class:aurora" } });
        using var restored = await Read();
        restored.RootElement.GetProperty("gains").EnumerateArray()
            .Single(item => item.GetProperty("gainId").GetGuid() == targetId).GetRawText().Should().Be(acceptedGainJson);
        (await store.FindOperationAsync(id, owner, acceptedCorrection, TestContext.CancellationToken)).Should().Be(acceptedReceipt);
        (await SourceRow(sourceA)).Should().Be(rowA);
        (await SourceRow(sourceB)).Should().Be(rowB);
        roller.Calls.Should().Be(4);
    }

    [TestMethod]
    public async Task PendingCorrection_RejectsActuallyUnappliedGrantWithoutMutation()
    {
        // arrange - the conditional pack's selected class stays present while its HP Grant becomes unavailable
        var binding = AuthoredTestPackExtensions.ConditionalGrantContent;
        await using var environment = new IntegrationTestEnvironment();
        var builder = new IntegrationHostBuilder().WithDriverAssemblies(typeof(Us02dLegacyMultiEntryTests).Assembly)
            .WithTestContext(TestContext).WithTestEnvironment(environment).WithAuthoredConditionalGrantTestPack();
        await builder.WithIsolatedApplicationStorageAsync(environment.DataDirectory, TestContext.CancellationToken);
        await using var host = builder.Build();
        using var client = host.CreateClient();
        using var created = await client.PostAsJsonAsync("/api/characters", new
        {
            name = "Unapplied pending Grant", rulesetId = "DND5E5", packId = binding.PackId,
            packVersion = binding.PackVersion, characterElementId = binding.CharacterElementId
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
        await Post("ability-generation", new { expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true });
        await Post("ability-scores", new { expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { intelligence = 16, constitution = 8 } });
        await Post("choices", new { expectedRevision = 2, operationId = Guid.NewGuid(),
            selectionId = "test:character:conditional/class", answers = new[] { "test:class:umbra" } });
        await using var scope = host.Services.CreateAsyncScope();
        var owner = host.Services.GetRequiredService<ICurrentUser>().UserId!.Value;
        var store = scope.ServiceProvider.GetRequiredService<ICharacterEditStore>();
        var state = (await store.ReadAsync(id, owner, TestContext.CancellationToken))!;
        var entry = ((CharacterComposition)state.Character.Build!.Composition).Facts!.AuthoredAdvancement!.Entries.Single().EntryId;
        await Post("authored-advancement/gains", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 3, expectedContent = binding, entryId = entry, targetLevel = 2,
            newGains = new[] { new { attainedLevel = 2, method = "physical-roll", rawInput = 4 } }
        });
        await Post("ability-scores", new { expectedRevision = 4, operationId = Guid.NewGuid(), inputs = new { intelligence = 8, constitution = 8 } });
        var db = scope.ServiceProvider.GetRequiredService<CharactersContext>();
        var raw = await db.Database.SqlQuery<string>(
            $"SELECT composition AS Value FROM character_build WHERE character_id = {id}").SingleAsync(TestContext.CancellationToken);
        var composition = JsonNode.Parse(raw)!;
        var ledger = composition["Facts"]!["AuthoredAdvancement"]!;
        ledger["Entries"]![0]!["Active"]!.GetValue<bool>().Should().BeTrue();
        var target = ledger["Gains"]!.AsArray().Single(gain => gain!["AttainedLevel"]!.GetValue<int>() == 2)!;
        var targetId = target["GainId"]!.GetValue<Guid>();
        // Pending with an unapplied Grant is a supported retained shape, but ordinary
        // edits cannot produce this exact ordering: seed only the owned SQLite fixture.
        target["State"] = "pending";
        target["ModifierAtGain"] = null;
        target["AcceptedBase"] = null;
        var seeded = composition.ToJsonString();
        await db.Database.ExecuteSqlAsync($"UPDATE character_build SET composition = {seeded} WHERE character_id = {id}",
            TestContext.CancellationToken);
        var before = (await store.ReadAsync(id, owner, TestContext.CancellationToken))!;
        before.Revision.Should().Be(5);

        // act - the actual correction endpoint must not treat the selected slot as an applied Grant
        using var response = await client.PostAsJsonAsync($"{root}/authored-advancement/gains/corrections", new
        {
            operationId = Guid.NewGuid(), expectedRevision = 5, expectedContent = binding,
            gainId = targetId, method = "physical-roll", rawInput = (int?)3
        }, TestContext.CancellationToken);

        // assert
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var after = (await store.ReadAsync(id, owner, TestContext.CancellationToken))!;
        after.Revision.Should().Be(5);
        JsonSerializer.Serialize((CharacterComposition)after.Character.Build!.Composition)
            .Should().Be(JsonSerializer.Serialize((CharacterComposition)before.Character.Build!.Composition));
        (await db.Database.SqlQuery<string>(
            $"SELECT composition AS Value FROM character_build WHERE character_id = {id}")
            .SingleAsync(TestContext.CancellationToken)).Should().Be(seeded);
    }

    private sealed class FixedRoller : IHitPointDieRoller
    {
        public int Calls { get; private set; }

        public int Roll(int dieSize)
        {
            dieSize.Should().BeOneOf(8, 10);
            Calls++;
            return 7;
        }
    }
}

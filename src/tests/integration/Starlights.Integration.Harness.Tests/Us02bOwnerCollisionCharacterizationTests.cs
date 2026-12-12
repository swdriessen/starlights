using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Platform.Hosting;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class Us02bOwnerCollisionCharacterizationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ConditionalDirectGrant_RetainsAcceptedRollAcrossRealStoreReopen()
    {
        // arrange
        var binding = AuthoredTestPackExtensions.ConditionalGrantContent;
        const string decision = "test:character:conditional/class";
        await using var environment = new IntegrationTestEnvironment();
        var directory = environment.DataDirectory;
        var roller = new CountingRoller();
        var builder = new IntegrationHostBuilder()
            .WithDriverAssemblies(typeof(Us02bOwnerCollisionCharacterizationTests).Assembly)
            .WithTestContext(TestContext).WithTestEnvironment(environment).WithAuthoredConditionalGrantTestPack()
            .ConfigureServices(services =>
            {
                services.RemoveAll<IHitPointDieRoller>();
                services.AddSingleton<IHitPointDieRoller>(roller);
            });
        await builder.WithIsolatedApplicationStorageAsync(directory, TestContext.CancellationToken);
        await using (var host = builder.Build())
        {
            using var client = host.CreateClient();
            using var created = await client.PostAsJsonAsync("/api/characters", new
            {
                name = "Disposable conditional Grant", rulesetId = "DND5E5",
                packId = binding.PackId, packVersion = binding.PackVersion,
                characterElementId = binding.CharacterElementId
            }, TestContext.CancellationToken);
            created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var json = JsonDocument.Parse(await created.Content.ReadAsStringAsync(TestContext.CancellationToken));
            var characterId = json.RootElement.GetProperty("id").GetGuid();
            var root = $"/api/characters/{characterId}";
            async Task Post(string suffix, object body)
            {
                using var response = await client.PostAsJsonAsync($"{root}/{suffix}", body, TestContext.CancellationToken);
                response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
            }
            await Post("ability-generation", new
                { expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true });
            await Post("ability-scores", new
                { expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { intelligence = 16, constitution = 8 } });
            await Post("choices", new
                { expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = decision, answers = new[] { "test:class:umbra" } });
            using var scope = host.Services.CreateScope();
            var owner = scope.ServiceProvider.GetRequiredService<ICurrentUser>().UserId!.Value;
            var store = scope.ServiceProvider.GetRequiredService<ICharacterEditStore>();
            var selected = (await store.ReadAsync(characterId, owner, TestContext.CancellationToken))!;
            var entryId = ((CharacterComposition)selected.Character.Build!.Composition)
                .Facts!.AuthoredAdvancement!.Entries.Single().EntryId;
            var rollId = Guid.NewGuid();
            await Post("authored-advancement/gains/preview", new
            {
                operationId = rollId, expectedRevision = 3, expectedContent = binding, entryId, targetLevel = 2,
                newGains = new[] { new { attainedLevel = 2, method = "application-roll", rawInput = (int?)null } }
            });
            await Post($"authored-advancement/operations/{rollId}/confirm",
                new { expectedRevision = 3, expectedContent = binding });
            var before = (await store.ReadAsync(characterId, owner, TestContext.CancellationToken))!;
            var beforeComposition = (CharacterComposition)before.Character.Build!.Composition;
            var rules = (BuildRules)scope.ServiceProvider.GetRequiredService<ICharacterBuildPolicyResolver>()
                .ValidatePinnedState("DND5E5", binding, beforeComposition);
            var gains = beforeComposition.Facts!.AuthoredAdvancement!.Gains.ToArray();
            gains.Single(gain => gain.Kind == "application-roll").RawInput.Should().Be(7);
            var receipt = await ReadReceipt(directory, rollId, TestContext.CancellationToken);
            receipt.Lifecycle.Should().Be("Accepted");
            receipt.Retained.Should().Be(1);

            // act - retain the selected slot while its direct Grant is unavailable
            await Post("ability-scores", new
                { expectedRevision = 4, operationId = Guid.NewGuid(), inputs = new { intelligence = 8, constitution = 8 } });
            var dormant = (await store.ReadAsync(characterId, owner, TestContext.CancellationToken))!;
            dormant.Revision.Should().Be(5);
            var dormantComposition = (CharacterComposition)dormant.Character.Build!.Composition;
            var ledger = dormantComposition.Facts!.AuthoredAdvancement!;
            ledger.Version.Should().Be(2);
            ledger.Entries.Single().EntryId.Should().Be(entryId);
            ledger.Entries.Single().Active.Should().BeTrue();
            ledger.Gains.Should().Equal(gains);
            dormantComposition.Facts.Choices[decision].Should().Equal("test:class:umbra");
            rules.View(dormantComposition).Statistics.Select(item => item.Id).Should().NotContain("hit-points");
            (await ReadReceipt(directory, rollId, TestContext.CancellationToken)).Should().Be(receipt);

            // act - restore eligibility and reopen without a new roll
            await Post("ability-scores", new
                { expectedRevision = 5, operationId = Guid.NewGuid(), inputs = new { intelligence = 16, constitution = 8 } });
            var restored = (await store.ReadAsync(characterId, owner, TestContext.CancellationToken))!;
            restored.Revision.Should().Be(6);
            var restoredComposition = (CharacterComposition)restored.Character.Build!.Composition;
            restoredComposition.Facts!.AuthoredAdvancement!.Entries.Single().EntryId.Should().Be(entryId);
            restoredComposition.Facts.AuthoredAdvancement.Gains.Should().Equal(gains);
            rules.View(restoredComposition).Statistics.Single(item => item.Id == "hit-points").Value.Should()
                .Be(rules.View(beforeComposition).Statistics.Single(item => item.Id == "hit-points").Value);
            (await ReadReceipt(directory, rollId, TestContext.CancellationToken)).Should().Be(receipt);
            roller.Calls.Should().Be(1);
        }
        await environment.DisposeAsync();
        Directory.Exists(directory).Should().BeFalse();
    }

    [TestMethod]
    public async Task SingleAbilityEdit_CharacterizesCollidingLegacyOwnersThroughRealStore()
    {
        // arrange
        var binding = AuthoredTestPackExtensions.OwnerCollisionContent;
        const string decision = "test:character:collision/p/q/class";
        await using var environment = new IntegrationTestEnvironment();
        var directory = environment.DataDirectory;
        var roller = new CountingRoller();
        var builder = new IntegrationHostBuilder()
            .WithDriverAssemblies(typeof(Us02bOwnerCollisionCharacterizationTests).Assembly)
            .WithTestContext(TestContext).WithTestEnvironment(environment).WithAuthoredOwnerCollisionTestPack()
            .ConfigureServices(services =>
            {
                services.RemoveAll<IHitPointDieRoller>();
                services.AddSingleton<IHitPointDieRoller>(roller);
            });
        await builder.WithIsolatedApplicationStorageAsync(directory, TestContext.CancellationToken);
        await using (var host = builder.Build())
        {
            using var client = host.CreateClient();
            using var created = await client.PostAsJsonAsync("/api/characters", new
            {
                name = "Disposable collision probe", rulesetId = "DND5E5",
                packId = binding.PackId, packVersion = binding.PackVersion,
                characterElementId = binding.CharacterElementId
            }, TestContext.CancellationToken);
            created.StatusCode.Should().Be(HttpStatusCode.Created,
                await created.Content.ReadAsStringAsync(TestContext.CancellationToken));
            using var createdJson = JsonDocument.Parse(await created.Content.ReadAsStringAsync(TestContext.CancellationToken));
            var characterId = createdJson.RootElement.GetProperty("id").GetGuid();
            var root = $"/api/characters/{characterId}";
            async Task Post(string suffix, object body)
            {
                using var response = await client.PostAsJsonAsync($"{root}/{suffix}", body, TestContext.CancellationToken);
                response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
            }
            await Post("ability-generation", new
                { expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true });
            await Post("ability-scores", new
                { expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { intelligence = 16, constitution = 8 } });
            await Post("choices", new
                { expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = decision, answers = new[] { "test:class:umbra" } });

            using var scope = host.Services.CreateScope();
            var owner = scope.ServiceProvider.GetRequiredService<ICurrentUser>().UserId!.Value;
            var store = scope.ServiceProvider.GetRequiredService<ICharacterEditStore>();
            var beforeRoll = (await store.ReadAsync(characterId, owner, TestContext.CancellationToken))!;
            var beforeFacts = (CharacterComposition)beforeRoll.Character.Build!.Composition;
            var entryId = beforeFacts.Facts!.AuthoredAdvancement!.Entries.Single().EntryId;
            var rollId = Guid.NewGuid();
            await Post("authored-advancement/gains/preview", new
            {
                operationId = rollId, expectedRevision = 3, expectedContent = binding,
                entryId, targetLevel = 2,
                newGains = new[] { new { attainedLevel = 2, method = "application-roll", rawInput = (int?)null } }
            });
            await Post($"authored-advancement/operations/{rollId}/confirm",
                new { expectedRevision = 3, expectedContent = binding });
            var before = (await store.ReadAsync(characterId, owner, TestContext.CancellationToken))!;
            before.Revision.Should().Be(4);
            var beforeComposition = (CharacterComposition)before.Character.Build!.Composition;
            var rules = (BuildRules)scope.ServiceProvider.GetRequiredService<ICharacterBuildPolicyResolver>()
                .ValidatePinnedState("DND5E5", binding, beforeComposition);
            rules.View(beforeComposition).Selections.Single(item => item.Id == decision).Name.Should().Be("Owner A: class");
            var advancement = beforeComposition.Facts!.AuthoredAdvancement!;
            var originalEntry = advancement.Entries.Single();
            var originalGains = advancement.Gains.ToArray();
            originalEntry.EntryId.Should().Be(entryId);
            originalEntry.Level.Should().Be(2);
            var generated = originalGains.Single(gain => gain.Kind == "application-roll");
            generated.RawInput.Should().Be(7);
            generated.RollOperationId.Should().Be(rollId);
            generated.State.Should().Be("accepted");
            generated.ModifierAtGain.Should().Be(3);
            generated.AcceptedBase.Should().Be(10);
            var starting = originalGains.Single(gain => gain.Kind == "automatic-starting");
            starting.State.Should().Be("accepted");
            starting.ModifierAtGain.Should().Be(3);
            starting.AcceptedBase.Should().Be(11);
            var beforeReceipt = await ReadReceipt(directory, rollId, TestContext.CancellationToken);
            beforeReceipt.Lifecycle.Should().Be("Accepted");
            beforeReceipt.Retained.Should().Be(1);
            roller.Calls.Should().Be(1);

            // act - inspect the same candidate without mutating persisted data
            var editId = Guid.NewGuid();
            var rulesets = scope.ServiceProvider.GetRequiredService<CharacterRulesets>();
            var ruleset = rulesets.GetRequired("DND5E5");
            var validatorKey = ((IRequiredCompositionContentValidation)ruleset).RequiredValidatorFor(binding)!;
            var provider = (AuthoredAdvancementCapabilityProvider)scope.ServiceProvider
                .GetRequiredService<IPersistedCompositionContentValidatorResolver>()
                .ResolveRequired(validatorKey, ruleset.CompositionType);
            var candidate = rules.AssignAbilities(beforeComposition, new Dictionary<string, int>
                { ["intelligence"] = 8, ["constitution"] = 16 });
            var matching = rules.View(candidate).Selections.Where(item => item.Id == decision).ToArray();
            matching.Should().ContainSingle();
            matching[0].Name.Should().Be("Owner B: class");
            var reconciled = (CharacterComposition)provider.Reconcile(beforeComposition, candidate,
                new(CompositionEditKind.AbilityInput, null, EditAcceptanceCandidate.Create(editId, 4)));
            reconciled.Facts!.AuthoredAdvancement!.Entries.Single().EntryId.Should().Be(entryId);
            reconciled.Facts.AuthoredAdvancement.Version.Should().Be(2);

            // act - inject a compound candidate through the real transaction boundary
            var forgedJson = JsonNode.Parse(JsonSerializer.Serialize(reconciled))!;
            forgedJson["Facts"]!["Choices"]!.AsObject().Remove(decision).Should().BeTrue();
            var forged = (CharacterComposition)((IPersistedCharacterCompositionDecoder)ruleset)
                .DeserializePersistedComposition(forgedJson.ToJsonString());
            var fakeEdit = new Mock<ICharacterCompositionEdit<CharacterComposition>>();
            fakeEdit.SetupGet(value => value.RulesetId).Returns("DND5E5");
            fakeEdit.SetupGet(value => value.Content).Returns(binding);
            fakeEdit.Setup(value => value.Apply(It.IsAny<ICharacterComposition>(), forged)).Returns(forged);
            var fakeReconciler = new Mock<ICharacterCompositionReconciler>();
            fakeReconciler.SetupGet(value => value.RulesetId).Returns("DND5E5");
            fakeReconciler.SetupGet(value => value.Content).Returns(binding);
            fakeReconciler.Setup(value => value.Reconcile(It.IsAny<ICharacterComposition>(),
                It.IsAny<ICharacterComposition>(), It.IsAny<CompositionEditContext>())).Returns(forged);
            var forgedId = Guid.NewGuid();
            var acceptance = EditAcceptanceCandidate.Create(forgedId, 4);
            before.Character.EnsureNavigation("concept", acceptance);
            before.Character.ApplyCompositionEdit(rules, fakeEdit.Object, forged, acceptance, fakeReconciler.Object);
            var forgedOperation = new CharacterEditOperationRequest(forgedId, "test-compound", binding, 4,
                CharacterOperationFingerprint.Create(characterId, "test-compound", binding, 4, new { forgedId }));
            Func<Task> inject = async () => await store.AcceptAsync(before.Character, forgedOperation, TestContext.CancellationToken);
            await inject.Should().ThrowAsync<InvalidSavedBuildCompositionException>().WithMessage("*Choice*");
            (await store.ReadAsync(characterId, owner, TestContext.CancellationToken))!.Revision.Should().Be(4);
            (await store.FindOperationAsync(characterId, owner, forgedId, TestContext.CancellationToken)).Should().BeNull();
            (await ReadReceipt(directory, rollId, TestContext.CancellationToken)).Should().Be(beforeReceipt);

            // act - a declared but forged B baseline must not replace the before-derived A baseline
            var reboundJson = JsonNode.Parse(JsonSerializer.Serialize(reconciled))!;
            var reboundEntry = reboundJson["Facts"]!["AuthoredAdvancement"]!["Entries"]![0]!;
            reboundEntry["Active"] = true;
            reboundEntry["ownerEvidence"]!["edges"] = JsonNode.Parse("""
                [{"kind":"grant","ruleId":"p","targetElementId":"test:rule:c"},
                 {"kind":"grant","ruleId":"q","targetElementId":"test:rule:b"}]
                """);
            var rebound = (CharacterComposition)((IPersistedCharacterCompositionDecoder)ruleset)
                .DeserializePersistedComposition(reboundJson.ToJsonString());
            fakeEdit.Setup(value => value.Apply(It.IsAny<ICharacterComposition>(), rebound)).Returns(rebound);
            fakeReconciler.Setup(value => value.Reconcile(It.IsAny<ICharacterComposition>(),
                It.IsAny<ICharacterComposition>(), It.IsAny<CompositionEditContext>())).Returns(rebound);
            var reboundId = Guid.NewGuid();
            var reboundAcceptance = EditAcceptanceCandidate.Create(reboundId, 4);
            var fresh = (await store.ReadAsync(characterId, owner, TestContext.CancellationToken))!;
            fresh.Character.EnsureNavigation("concept", reboundAcceptance);
            fresh.Character.ApplyCompositionEdit(rules, fakeEdit.Object, rebound, reboundAcceptance, fakeReconciler.Object);
            var reboundOperation = new CharacterEditOperationRequest(reboundId, "test-rebound", binding, 4,
                CharacterOperationFingerprint.Create(characterId, "test-rebound", binding, 4, new { reboundId }));
            Func<Task> injectRebound = async () => await store.AcceptAsync(fresh.Character, reboundOperation, TestContext.CancellationToken);
            await injectRebound.Should().ThrowAsync<InvalidSavedBuildCompositionException>().WithMessage("*owner*");
            (await store.ReadAsync(characterId, owner, TestContext.CancellationToken))!.Revision.Should().Be(4);
            (await store.FindOperationAsync(characterId, owner, reboundId, TestContext.CancellationToken)).Should().BeNull();
            (await ReadReceipt(directory, rollId, TestContext.CancellationToken)).Should().Be(beforeReceipt);

            // act - real authorized edit
            using var edit = await client.PostAsJsonAsync($"{root}/ability-scores", new
            {
                expectedRevision = 4, operationId = editId,
                inputs = new { intelligence = 8, constitution = 16 }
            }, TestContext.CancellationToken);
            var editBody = await edit.Content.ReadAsStringAsync(TestContext.CancellationToken);

            // assert
            edit.StatusCode.Should().Be(HttpStatusCode.OK, editBody);
            var after = (await store.ReadAsync(characterId, owner, TestContext.CancellationToken))!;
            after.Revision.Should().Be(5);
            var afterComposition = (CharacterComposition)after.Character.Build!.Composition;
            var dormantView = rules.View(afterComposition);
            dormantView.Selections.Single(item => item.Id == decision).Name.Should().Be("Owner B: class");
            dormantView.Selections.Single(item => item.Id == decision).AnswerStatuses.Single().Reasons
                .Select(reason => reason.Code).Should().Contain("class.owner-conflict");
            dormantView.Statistics.Select(item => item.Id).Should().NotContain("hit-points");
            dormantView.Entries.Should().BeEmpty();
            afterComposition.Facts!.Inputs["intelligence"].Should().Be(8);
            afterComposition.Facts.Inputs["constitution"].Should().Be(16);
            afterComposition.Facts.Choices[decision].Should().Equal("test:class:umbra");
            var dormantLedger = afterComposition.Facts.AuthoredAdvancement!;
            dormantLedger.Version.Should().Be(2);
            var dormantEntry = dormantLedger.Entries.Single();
            dormantEntry.EntryId.Should().Be(originalEntry.EntryId);
            dormantEntry.Level.Should().Be(originalEntry.Level);
            dormantEntry.Active.Should().BeFalse();
            using var serialized = JsonDocument.Parse(JsonSerializer.Serialize(afterComposition));
            var baseline = serialized.RootElement.GetProperty("Facts").GetProperty("AuthoredAdvancement")
                .GetProperty("Entries")[0].GetProperty("ownerEvidence");
            baseline.GetProperty("kind").GetString().Should().Be("legacy-validation-baseline");
            baseline.GetProperty("rootElementId").GetString().Should().Be(binding.CharacterElementId);
            baseline.GetProperty("decisionRuleId").GetString().Should().Be("class");
            baseline.GetProperty("grantId").GetString().Should().Be("vitality");
            baseline.GetProperty("grantTargetElementId").GetString().Should().Be("test:feature:vitality");
            var edge = baseline.GetProperty("edges").EnumerateArray().Single();
            edge.GetProperty("kind").GetString().Should().Be("grant");
            edge.GetProperty("ruleId").GetString().Should().Be("p/q");
            edge.GetProperty("targetElementId").GetString().Should().Be("test:rule:a");
            dormantLedger.Gains.Should().Equal(originalGains);
            (await ReadReceipt(directory, rollId, TestContext.CancellationToken)).Should().Be(beforeReceipt);
            (await store.FindOperationAsync(characterId, owner, rollId, TestContext.CancellationToken))
                .Should().BeOfType<CharacterAcceptedOperationReceipt>();
            (await store.FindOperationAsync(characterId, owner, editId, TestContext.CancellationToken)).Should().NotBeNull();

            // act - the alternate owner cannot overwrite the retained choice
            var collisionId = Guid.NewGuid();
            using var collision = await client.PostAsJsonAsync($"{root}/choices", new
            {
                expectedRevision = 5, operationId = collisionId,
                selectionId = decision, answers = new[] { "test:class:umbra" }
            }, TestContext.CancellationToken);
            collision.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var afterCollision = (await store.ReadAsync(characterId, owner, TestContext.CancellationToken))!;
            afterCollision.Revision.Should().Be(5);
            JsonSerializer.Serialize((CharacterComposition)afterCollision.Character.Build!.Composition)
                .Should().Be(JsonSerializer.Serialize(afterComposition));
            (await store.FindOperationAsync(characterId, owner, collisionId, TestContext.CancellationToken)).Should().BeNull();
            (await ReadReceipt(directory, rollId, TestContext.CancellationToken)).Should().Be(beforeReceipt);
            var staleId = Guid.NewGuid();
            using var stale = await client.PostAsJsonAsync($"{root}/ability-scores", new
            {
                expectedRevision = 4, operationId = staleId,
                inputs = new { intelligence = 16, constitution = 8 }
            }, TestContext.CancellationToken);
            stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await store.ReadAsync(characterId, owner, TestContext.CancellationToken))!.Revision.Should().Be(5);
            (await store.FindOperationAsync(characterId, owner, staleId, TestContext.CancellationToken)).Should().BeNull();
            (await ReadReceipt(directory, rollId, TestContext.CancellationToken)).Should().Be(beforeReceipt);

            // act - restore the original owner and reopen through the real store
            await Post("ability-scores", new
                { expectedRevision = 5, operationId = Guid.NewGuid(), inputs = new { intelligence = 16, constitution = 8 } });
            var restored = (await store.ReadAsync(characterId, owner, TestContext.CancellationToken))!;
            restored.Revision.Should().Be(6);
            var restoredComposition = (CharacterComposition)restored.Character.Build!.Composition;
            var restoredLedger = restoredComposition.Facts!.AuthoredAdvancement!;
            restoredLedger.Version.Should().Be(2);
            restoredLedger.Entries.Single().EntryId.Should().Be(entryId);
            restoredLedger.Entries.Single().Active.Should().BeTrue();
            restoredLedger.Gains.Should().Equal(originalGains);
            restoredComposition.Facts.Choices[decision].Should().Equal("test:class:umbra");
            var restoredView = rules.View(restoredComposition);
            restoredView.Selections.Single(item => item.Id == decision).Name.Should().Be("Owner A: class");
            restoredView.Statistics.Single(item => item.Id == "hit-points").Value.Should()
                .Be(rules.View(beforeComposition).Statistics.Single(item => item.Id == "hit-points").Value);
            (await ReadReceipt(directory, rollId, TestContext.CancellationToken)).Should().Be(beforeReceipt);
            roller.Calls.Should().Be(1);
            Console.WriteLine("Real-store A/B/A conversion and restoration retained the entry, gains and receipt; roller calls " + roller.Calls);
        }
        await environment.DisposeAsync();
        Directory.Exists(directory).Should().BeFalse();
        Console.WriteLine("Owned temporary SQLite directory removed.");
    }

    private static async Task<(string Lifecycle, long Retained, string Fingerprint, string Digest, string Payload, long Revision)>
        ReadReceipt(string directory, Guid id, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection($"Data Source={Path.Combine(directory, "characters.db")};Pooling=False");
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT lifecycle_state, retained_as_evidence, fingerprint, capability_payload_digest, capability_payload, revision
            FROM character_edit_operations WHERE UPPER(operation_id) = UPPER($operation)
            """;
        command.Parameters.AddWithValue("$operation", id.ToString());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        (await reader.ReadAsync(cancellationToken)).Should().BeTrue();
        var result = (reader.GetString(0), reader.GetInt64(1), reader.GetString(2),
            reader.GetString(3), reader.GetString(4), reader.GetInt64(5));
        (await reader.ReadAsync(cancellationToken)).Should().BeFalse();
        return result;
    }

    private sealed class CountingRoller : IHitPointDieRoller
    {
        public int Calls { get; private set; }
        public int Roll(int dieSize)
        {
            dieSize.Should().Be(8);
            Calls++;
            return 7;
        }
    }
}

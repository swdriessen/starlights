using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Data.Common;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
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
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Platform.Hosting;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.Integration.Harness.Tests;

/// <summary>Exercises the retained receipt marker and build CAS using the real authored provider.</summary>
[TestClass]
public sealed class Us02bReceiptRaceTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CorrectionConfirmations_AtSameRevision_OnlyOneChangesTheGain(bool sqlServer)
    {
        // arrange
        var sql = sqlServer ? Environment.GetEnvironmentVariable("US02B_SQL_CONNECTION") : null;
        if (sqlServer && string.IsNullOrWhiteSpace(sql))
        {
            Assert.Inconclusive("An exclusively owned SQL Server database is required for this case.");
        }
        if (sqlServer)
        {
            var connection = new SqlConnectionStringBuilder(sql)
            {
                InitialCatalog = new SqlConnectionStringBuilder(sql).InitialCatalog + "_correction_race"
            };
            sql = connection.ConnectionString;
        }
        await using var environment = new IntegrationTestEnvironment();
        var roller = new CorrectionRaceRoller();
        var builder = new IntegrationHostBuilder().WithDriverAssemblies(typeof(Us02bReceiptRaceTests).Assembly)
            .WithTestContext(TestContext).WithTestEnvironment(environment).WithAuthoredProgressionTestPack()
            .ConfigureServices(services =>
            {
                services.RemoveAll<IHitPointDieRoller>();
                services.AddSingleton<IHitPointDieRoller>(roller);
            });
        await builder.WithIsolatedApplicationStorageAsync(environment.DataDirectory, TestContext.CancellationToken, sql);
        await using var host = builder.Build();
        using var client = host.CreateClient();
        using var create = await client.PostAsJsonAsync("/api/characters", new
        {
            name = "Correction race", rulesetId = "DND5E5", packId = AuthoredTestPackExtensions.Content.PackId,
            packVersion = AuthoredTestPackExtensions.Content.PackVersion,
            characterElementId = AuthoredTestPackExtensions.Content.CharacterElementId
        }, TestContext.CancellationToken);
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var id = created.RootElement.GetProperty("id").GetGuid();
        var root = $"/api/characters/{id}";
        var route = $"{root}/authored-advancement";
        async Task Post(string suffix, object body)
        {
            using var response = await client.PostAsJsonAsync($"{root}/{suffix}", body, TestContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        await Post("ability-generation", new
        {
            expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true
        });
        await Post("ability-scores", new
        {
            expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { constitution = 14, intelligence = 8 }
        });
        await Post("choices", new
        {
            expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = "test:character:authored/class",
            answers = new[] { "test:class:aurora" }
        });
        using var start = await client.GetAsync($"{route}/build", TestContext.CancellationToken);
        using var starting = JsonDocument.Parse(await start.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var entry = starting.RootElement.GetProperty("entries")[0].GetProperty("entryId").GetGuid();
        var sourceId = Guid.NewGuid();
        await Post("authored-advancement/gains/preview", new
        {
            operationId = sourceId, expectedRevision = 3, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 2,
            newGains = new[] { new { attainedLevel = 2, method = "application-roll", rawInput = (int?)null } }
        });
        await Post($"authored-advancement/operations/{sourceId}/confirm",
            new { expectedRevision = 3, expectedContent = AuthoredTestPackExtensions.Content });
        using var beforeResponse = await client.GetAsync($"{route}/build", TestContext.CancellationToken);
        using var before = JsonDocument.Parse(await beforeResponse.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var gain = before.RootElement.GetProperty("gains").EnumerateArray()
            .Single(item => item.GetProperty("attainedLevel").GetInt32() == 2).GetProperty("gainId").GetGuid();
        var originalStartingGain = before.RootElement.GetProperty("gains").EnumerateArray()
            .Single(item => item.GetProperty("attainedLevel").GetInt32() == 1).GetRawText();
        var originalEntry = before.RootElement.GetProperty("entries")[0].GetProperty("entryId").GetGuid();
        var originalContent = before.RootElement.GetProperty("content").GetRawText();
        var winnerId = Guid.NewGuid();
        var loserId = Guid.NewGuid();
        foreach (var operation in new[] { winnerId, loserId })
        {
            await Post("authored-advancement/gains/corrections/preview", new
            {
                operationId = operation, expectedRevision = 4, expectedContent = AuthoredTestPackExtensions.Content,
                gainId = gain, method = "application-roll", rawInput = (int?)null
            });
        }
        roller.Calls.Should().Be(3);
        using var scope = host.Services.CreateScope();
        var owner = scope.ServiceProvider.GetRequiredService<ICurrentUser>().UserId!.Value;
        var regular = scope.ServiceProvider.GetRequiredService<ICharacterEditStore>();
        var state = (await regular.ReadAsync(id, owner, TestContext.CancellationToken))!;
        var winnerReceipt = (await regular.FindOperationAsync(id, owner, winnerId, TestContext.CancellationToken))!;
        var loserReceipt = (await regular.FindOperationAsync(id, owner, loserId, TestContext.CancellationToken))!;
        var sourceReceipt = (await regular.FindOperationAsync(id, owner, sourceId, TestContext.CancellationToken))!
            .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
        var kind = AuthoredAdvancementCapabilityProvider.CorrectionOperationKind;
        var winnerRequest = new CharacterEditOperationRequest(winnerId, kind, AuthoredTestPackExtensions.Content, 4,
            winnerReceipt.Fingerprint);
        var loserRequest = new CharacterEditOperationRequest(loserId, kind, AuthoredTestPackExtensions.Content, 4,
            loserReceipt.Fingerprint);
        var rulesets = scope.ServiceProvider.GetRequiredService<CharacterRulesets>();
        var resolver = scope.ServiceProvider.GetRequiredService<IPersistedCompositionContentValidatorResolver>();
        var ruleset = rulesets.GetRequired("DND5E5");
        var key = ((IRequiredCompositionContentValidation)ruleset).RequiredValidatorFor(AuthoredTestPackExtensions.Content)!;
        var provider = (AuthoredAdvancementCapabilityProvider)resolver.ResolveRequired(key, ruleset.CompositionType);
        var rules = scope.ServiceProvider.GetRequiredService<ICharacterBuildPolicyResolver>()
            .ValidatePinnedState("DND5E5", key.Content, state.Character.Build!.Composition);
        Task<Starlights.Modules.Characters.Domain.Characters.Character> Apply(
            Starlights.Modules.Characters.Domain.Characters.Character character, string payload,
            EditAcceptanceCandidate acceptance, CancellationToken _)
        {
            character.EnsureNavigation("concept", acceptance);
            character.ApplyCompositionEdit(rules, provider, AuthoredGainCorrectionPayload.Deserialize(payload),
                acceptance, provider);
            return Task.FromResult(character);
        }
        var options = new DbContextOptionsBuilder<CharactersContext>();
        if (sqlServer) { options.UseSqlServer(sql); }
        else { options.UseSqlite($"Data Source={Path.Combine(environment.DataDirectory, "characters.db")};Pooling=False;Default Timeout=1"); }
        var commitGate = new BeforeCommit();
        var winnerBoundaries = new RaceBoundaries();
        var loserBoundaries = new RaceBoundaries();
        var winnerOptions = new DbContextOptionsBuilder<CharactersContext>(options.Options)
            .AddInterceptors(winnerBoundaries.Transactions, winnerBoundaries.Commands, commitGate);
        var winner = new CharacterEditStore(new TestFactory(winnerOptions.Options), rulesets, resolver,
            NullLogger<CharacterEditStore>.Instance);
        var loserOptions = new DbContextOptionsBuilder<CharactersContext>(options.Options)
            .AddInterceptors(loserBoundaries.Transactions, loserBoundaries.Commands);
        var loser = new CharacterEditStore(new TestFactory(loserOptions.Options), rulesets, resolver,
            NullLogger<CharacterEditStore>.Instance);
        var winnerRead = NewSignal();
        var loserRead = NewSignal();
        var releaseWinnerRead = NewSignal();
        var releaseLoserRead = NewSignal();
        var winnerCharacter = (await regular.ReadAsync(id, owner, TestContext.CancellationToken))!.Character;
        var loserCharacter = (await regular.ReadAsync(id, owner, TestContext.CancellationToken))!.Character;
        async Task<Starlights.Modules.Characters.Domain.Characters.Character> ApplyAtReadBarrier(
            Starlights.Modules.Characters.Domain.Characters.Character character, string payload,
            EditAcceptanceCandidate acceptance, CancellationToken cancellationToken)
        {
            // ConfirmPreviewAsync calls this only after its transaction has read the
            // preview and current build and accepted the expected revision.
            if (acceptance.OperationId == winnerId)
            {
                winnerRead.TrySetResult();
                await releaseWinnerRead.Task.WaitAsync(cancellationToken);
            }
            else if (acceptance.OperationId == loserId)
            {
                loserRead.TrySetResult();
                await releaseLoserRead.Task.WaitAsync(cancellationToken);
            }
            return await Apply(character, payload, acceptance, cancellationToken);
        }

        // act
        var winnerTask = winner.ConfirmPreviewAsync(winnerCharacter, owner, winnerRequest,
            ApplyAtReadBarrier, TestContext.CancellationToken);
        Task<CharacterOperationResult>? loserTask = null;
        CharacterOperationResult? accepted = null;
        CharacterOperationResult? stale = null;
        SqliteException? loserLockFailure = null;
        var loserTransactionStartedBeforeWinnerCommit = false;
        var loserReadSameRevisionBeforeWinnerCommit = false;
        var loserBuildCasAttempted = false;
        try
        {
            await winnerRead.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.CancellationToken);
            loserTask = Task.Run(() => loser.ConfirmPreviewAsync(loserCharacter, owner, loserRequest,
                ApplyAtReadBarrier, TestContext.CancellationToken), TestContext.CancellationToken);
            await loserBoundaries.Transactions.StartAttempted.Task.WaitAsync(
                TimeSpan.FromSeconds(15), TestContext.CancellationToken);
            var observed = await Task.WhenAny(loserRead.Task,
                Task.Delay(TimeSpan.FromMilliseconds(250), TestContext.CancellationToken), loserTask);
            loserTransactionStartedBeforeWinnerCommit = loserBoundaries.Transactions.StartedCount > 0;
            loserReadSameRevisionBeforeWinnerCommit = loserRead.Task.IsCompletedSuccessfully;
            if (loserTask.IsFaulted)
            {
                try
                {
                    stale = await loserTask;
                }
                catch (SqliteException exception)
                {
                    loserLockFailure = exception;
                }
            }
            TestContext.WriteLine(
                $"SQLite confirm arbitration before winner commit: loserTransactionStarted={loserTransactionStartedBeforeWinnerCommit}; loserReadSameRevision={loserReadSameRevisionBeforeWinnerCommit}; beginOrReadFinished={observed == loserTask};");

            releaseWinnerRead.TrySetResult();
            await commitGate.Arrived.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.CancellationToken);
            if (loserReadSameRevisionBeforeWinnerCommit)
            {
                releaseLoserRead.TrySetResult();
                try
                {
                    stale = await loserTask.WaitAsync(TimeSpan.FromSeconds(3), TestContext.CancellationToken);
                }
                catch (SqliteException exception)
                {
                    loserLockFailure = exception;
                }
            }
            loserBuildCasAttempted = loserBoundaries.Commands.BuildCasAttempted;
            commitGate.Release.TrySetResult();
            accepted = await winnerTask;
            if (stale is null)
            {
                try
                {
                    stale = await loserTask.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);
                }
                catch (SqliteException exception)
                {
                    loserLockFailure = exception;
                }
            }
        }
        finally
        {
            releaseWinnerRead.TrySetResult();
            releaseLoserRead.TrySetResult();
            commitGate.Release.TrySetResult();
            if (!winnerTask.IsCompleted)
            {
                try { await winnerTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken); }
                catch (Exception) { }
            }
            if (loserTask is { IsCompleted: false })
            {
                try { await loserTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken); }
                catch (Exception) { }
            }
        }
        stale ??= await loser.ConfirmPreviewAsync(loserCharacter, owner, loserRequest, Apply,
            TestContext.CancellationToken);

        // assert
        winnerRead.Task.IsCompletedSuccessfully.Should().BeTrue();
        winnerBoundaries.Transactions.StartedCount.Should().Be(1);
        winnerBoundaries.Commands.BuildCasAttempted.Should().BeTrue();
        if (loserReadSameRevisionBeforeWinnerCommit)
        {
            loserBoundaries.Transactions.StartedCount.Should().Be(1);
            loserBuildCasAttempted.Should().BeTrue();
            loserLockFailure.Should().NotBeNull("SQLite must serialize the competing write after both reads");
            loserLockFailure!.SqliteErrorCode.Should().Be(5);
        }
        else
        {
            loserBuildCasAttempted.Should().BeFalse(
                "the loser did not pass the expected-revision read before the winner committed");
            loserRead.Task.IsCompleted.Should().BeFalse();
        }
        loserLockFailure?.SqliteErrorCode.Should().Be(5);
        accepted.Should().BeOfType<CharacterAcceptedOperationReceipt>().Which.AcceptedRevision.Should().Be(5);
        stale.Should().BeOfType<CharacterPreviewOperation>().Which.LifecycleState
            .Should().Be(CharacterEditOperationLifecycle.PreviewStale);
        var reopened = (await regular.ReadAsync(id, owner, TestContext.CancellationToken))!;
        reopened.Revision.Should().Be(5);
        var corrected = ((CharacterComposition)reopened.Character.Build!.Composition).Facts!.AuthoredAdvancement!.Gains
            .Single(item => item.GainId == gain);
        corrected.LastCorrectionOperationId.Should().Be(winnerId);
        corrected.RawInput.Should().Be(7);
        corrected.AcceptedBase.Should().Be(9);
        corrected.EntryId.Should().Be(entry);
        using var afterResponse = await client.GetAsync($"{route}/build", TestContext.CancellationToken);
        afterResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        using var after = JsonDocument.Parse(await afterResponse.Content.ReadAsStringAsync(TestContext.CancellationToken));
        after.RootElement.GetProperty("content").GetRawText().Should().Be(originalContent);
        after.RootElement.GetProperty("entries")[0].GetProperty("entryId").GetGuid().Should().Be(originalEntry);
        after.RootElement.GetProperty("gains").EnumerateArray()
            .Single(item => item.GetProperty("attainedLevel").GetInt32() == 1).GetRawText().Should().Be(originalStartingGain);
        var sourceAfter = (await regular.FindOperationAsync(id, owner, sourceId, TestContext.CancellationToken))!
            .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
        sourceAfter.CapabilityPayload.Should().Be(sourceReceipt.CapabilityPayload);
        sourceAfter.CapabilityPayloadDigest.Should().Be(sourceReceipt.CapabilityPayloadDigest);
        sourceAfter.Fingerprint.Should().Be(sourceReceipt.Fingerprint);
        (await regular.ConfirmPreviewAsync(reopened.Character, owner, winnerRequest, Apply, TestContext.CancellationToken))
            .Should().BeOfType<CharacterAcceptedOperationReceipt>().Which.AcceptedRevision.Should().Be(5);
        (await regular.ConfirmPreviewAsync(reopened.Character, owner, loserRequest, Apply, TestContext.CancellationToken))
            .Should().BeOfType<CharacterPreviewOperation>().Which.LifecycleState
            .Should().Be(CharacterEditOperationLifecycle.PreviewStale);
        await using var verify = new CharactersContext(options.Options);
        var rows = await verify.Set<CharacterEditOperationRecord>()
            .Where(item => item.OperationId == sourceId || item.OperationId == winnerId || item.OperationId == loserId)
            .ToListAsync(TestContext.CancellationToken);
        rows.Single(item => item.OperationId == sourceId).RetainedAsEvidence.Should().BeTrue();
        rows.Single(item => item.OperationId == winnerId).RetainedAsEvidence.Should().BeTrue();
        rows.Single(item => item.OperationId == loserId).RetainedAsEvidence.Should().BeFalse();
        roller.Calls.Should().Be(3, "confirmation and conflict handling cannot draw again");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ActualProvider_UnknownCommitReplayAndFailedConfirmationAreAtomic(bool sqlServer)
    {
        var sql = sqlServer ? Environment.GetEnvironmentVariable("US02B_SQL_CONNECTION") : null;
        if (sqlServer && string.IsNullOrWhiteSpace(sql))
        {
            Assert.Inconclusive("An exclusively owned SQL Server database is required for this case.");
        }
        if (sqlServer)
        {
            var connection = new SqlConnectionStringBuilder(sql)
            {
                InitialCatalog = new SqlConnectionStringBuilder(sql).InitialCatalog + "_fault"
            };
            sql = connection.ConnectionString;
        }
        await using var environment = new IntegrationTestEnvironment();
        var builder = new IntegrationHostBuilder().WithDriverAssemblies(typeof(Us02bReceiptRaceTests).Assembly)
            .WithTestContext(TestContext).WithTestEnvironment(environment).WithAuthoredProgressionTestPack();
        await builder.WithIsolatedApplicationStorageAsync(environment.DataDirectory, TestContext.CancellationToken, sql);
        await using var host = builder.Build();
        using var client = host.CreateClient();
        using var create = await client.PostAsJsonAsync("/api/characters", new
        {
            name = "Actual provider fault", rulesetId = "DND5E5", packId = AuthoredTestPackExtensions.Content.PackId,
            packVersion = AuthoredTestPackExtensions.Content.PackVersion,
            characterElementId = AuthoredTestPackExtensions.Content.CharacterElementId
        }, TestContext.CancellationToken);
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var id = created.RootElement.GetProperty("id").GetGuid();
        using var generation = await client.PostAsJsonAsync($"/api/characters/{id}/ability-generation",
            new { expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true },
            TestContext.CancellationToken);
        generation.StatusCode.Should().Be(HttpStatusCode.OK);
        using var scores = await client.PostAsJsonAsync($"/api/characters/{id}/ability-scores",
            new { expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { constitution = 8, intelligence = 16 } },
            TestContext.CancellationToken);
        scores.StatusCode.Should().Be(HttpStatusCode.OK);
        using var choice = await client.PostAsJsonAsync($"/api/characters/{id}/choices",
            new { expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = "test:character:authored/class", answers = new[] { "test:class:aurora" } },
            TestContext.CancellationToken);
        choice.StatusCode.Should().Be(HttpStatusCode.OK);
        using var scope = host.Services.CreateScope();
        var owner = scope.ServiceProvider.GetRequiredService<ICurrentUser>().UserId!.Value;
        var regular = scope.ServiceProvider.GetRequiredService<ICharacterEditStore>();
        var state = (await regular.ReadAsync(id, owner, TestContext.CancellationToken))!;
        var rulesets = scope.ServiceProvider.GetRequiredService<CharacterRulesets>();
        var ruleset = rulesets.GetRequired("DND5E5");
        var resolver = scope.ServiceProvider.GetRequiredService<IPersistedCompositionContentValidatorResolver>();
        var key = ((IRequiredCompositionContentValidation)ruleset).RequiredValidatorFor(AuthoredTestPackExtensions.Content)!;
        var provider = (AuthoredAdvancementCapabilityProvider)resolver.ResolveRequired(key, ruleset.CompositionType);
        var facts = (CharacterComposition)state.Character.Build!.Composition;
        var entry = facts.Facts!.AuthoredAdvancement!.Entries.Single().EntryId;
        var intent = new AuthoredHitPointPreviewPayload.RequestIntent(Guid.NewGuid(), 3, key.Content, entry, 2,
            [new(2, "application-roll", null)]);
        const string kind = "dnd-authored-advancement-level-edit:v1";
        var request = new CharacterEditOperationRequest(intent.OperationId, kind, key.Content, 3,
            CharacterOperationFingerprint.Create(id, kind, key.Content, 3, intent));
        var roller = new CountingRoller();
        var validation = CharacterCompositionValidationContext.Persisted(id, owner, "DND5E5", key.Content, 3,
            AuthoredTestPackExtensions.ExpectedSha256);
        Task<string> Generate(CancellationToken _)
        {
            return Task.FromResult(provider.PrepareLevelPreview(facts, validation, intent, roller).Serialize());
        }
        var options = new DbContextOptionsBuilder<CharactersContext>();
        if (sqlServer) { options.UseSqlServer(sql); }
        else { options.UseSqlite($"Data Source={Path.Combine(environment.DataDirectory, "characters.db")};Pooling=False"); }
        var faulty = new CharacterEditStore(new FaultFactory(options.Options, true), rulesets, resolver,
            NullLogger<CharacterEditStore>.Instance);
        Func<Task> unknownAttempt = async () => await faulty.PreparePreviewAsync(id, owner, request, Generate,
            TestContext.CancellationToken);
        var unknown = (await unknownAttempt.Should().ThrowAsync<CharacterOperationOutcomeUnknownException>()).Which;
        var failures = unknown.InnerException.Should().BeOfType<AggregateException>().Which.InnerExceptions;
        failures.Should().ContainSingle(item => item.Message == "faulted commit acknowledgement");
        failures.Should().ContainSingle(item => item.Message == "faulted owner receipt lookup");
        roller.Calls.Should().Be(1);
        (await regular.PreparePreviewAsync(id, owner, request, Generate, TestContext.CancellationToken))
            .Should().BeOfType<CharacterPreviewOperation>();
        roller.Calls.Should().Be(1);
        var rules = scope.ServiceProvider.GetRequiredService<ICharacterBuildPolicyResolver>()
            .ValidatePinnedState("DND5E5", key.Content, facts);
        Task<Starlights.Modules.Characters.Domain.Characters.Character> Apply(
            Starlights.Modules.Characters.Domain.Characters.Character character, string payload,
            EditAcceptanceCandidate acceptance, CancellationToken _)
        {
            character.EnsureNavigation("concept", acceptance);
            character.ApplyCompositionEdit(rules, provider, AuthoredHitPointPreviewPayload.Deserialize(payload),
                acceptance, provider);
            return Task.FromResult(character);
        }
        var rollbackStore = new CharacterEditStore(new FaultFactory(options.Options, false), rulesets, resolver,
            NullLogger<CharacterEditStore>.Instance);
        Func<Task> interrupted = async () => await rollbackStore.ConfirmPreviewAsync(
            state.Character, owner, request, Apply, TestContext.CancellationToken);
        await interrupted.Should().ThrowAsync<IOException>().WithMessage("faulted receipt acceptance");
        var unchanged = (await regular.ReadAsync(id, owner, TestContext.CancellationToken))!;
        unchanged.Revision.Should().Be(3);
        ((CharacterComposition)unchanged.Character.Build!.Composition).Facts!.AuthoredAdvancement!.Gains
            .Should().ContainSingle();
        (await regular.FindOperationAsync(id, owner, intent.OperationId, TestContext.CancellationToken))!
            .Should().BeOfType<CharacterPreviewOperation>().Which.LifecycleState
            .Should().Be(CharacterEditOperationLifecycle.PreviewReady);
        (await regular.ConfirmPreviewAsync(unchanged.Character, owner, request, Apply, TestContext.CancellationToken))
            .Should().BeOfType<CharacterAcceptedOperationReceipt>().Which.AcceptedRevision.Should().Be(4);
        var reopened = (await regular.ReadAsync(id, owner, TestContext.CancellationToken))!;
        reopened.Revision.Should().Be(4);
        ((CharacterComposition)reopened.Character.Build!.Composition).Facts!.AuthoredAdvancement!.Gains
            .Should().HaveCount(2);
        roller.Calls.Should().Be(1);

        // arrange - correct the accepted gain using a newly reserved operation
        var correctionFacts = (CharacterComposition)reopened.Character.Build.Composition;
        var originalFacts = JsonSerializer.Serialize(correctionFacts);
        var originalGain = correctionFacts.Facts!.AuthoredAdvancement!.Gains.Single(item => item.AttainedLevel == 2);
        var originalSource = (await regular.FindOperationAsync(id, owner, intent.OperationId, TestContext.CancellationToken))!
            .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
        var correctionIntent = new AuthoredGainCorrectionPayload.RequestIntent(Guid.NewGuid(), 4, key.Content,
            originalGain.GainId, "application-roll", null);
        var correctionKind = AuthoredAdvancementCapabilityProvider.CorrectionOperationKind;
        var correctionRequest = new CharacterEditOperationRequest(correctionIntent.OperationId, correctionKind, key.Content, 4,
            CharacterOperationFingerprint.Create(id, correctionKind, key.Content, 4, correctionIntent));
        var correctionValidation = CharacterCompositionValidationContext.Persisted(id, owner, "DND5E5", key.Content, 4,
            AuthoredTestPackExtensions.ExpectedSha256);
        Task<string> GenerateCorrection(CancellationToken _)
        {
            return Task.FromResult(provider.PrepareGainCorrection(correctionFacts, correctionValidation, correctionIntent, roller)
                .Serialize());
        }
        Task<Starlights.Modules.Characters.Domain.Characters.Character> ApplyCorrection(
            Starlights.Modules.Characters.Domain.Characters.Character character, string payload,
            EditAcceptanceCandidate acceptance, CancellationToken _)
        {
            character.EnsureNavigation("concept", acceptance);
            character.ApplyCompositionEdit(rules, provider, AuthoredGainCorrectionPayload.Deserialize(payload),
                acceptance, provider);
            return Task.FromResult(character);
        }
        var correctionFaulty = new CharacterEditStore(new FaultFactory(options.Options, true), rulesets, resolver,
            NullLogger<CharacterEditStore>.Instance);

        // act - lose the preview acknowledgement, then fail receipt acceptance
        Func<Task> unknownCorrection = async () => await correctionFaulty.PreparePreviewAsync(
            id, owner, correctionRequest, GenerateCorrection, TestContext.CancellationToken);
        await unknownCorrection.Should().ThrowAsync<CharacterOperationOutcomeUnknownException>();
        roller.Calls.Should().Be(2);
        var preparedCorrection = (await regular.PreparePreviewAsync(id, owner, correctionRequest, GenerateCorrection,
            TestContext.CancellationToken)).Should().BeOfType<CharacterPreviewOperation>().Subject;
        roller.Calls.Should().Be(2);
        var correctionRollback = new CharacterEditStore(new FaultFactory(options.Options, false), rulesets, resolver,
            NullLogger<CharacterEditStore>.Instance);
        Func<Task> interruptedCorrection = async () => await correctionRollback.ConfirmPreviewAsync(
            reopened.Character, owner, correctionRequest, ApplyCorrection, TestContext.CancellationToken);
        await interruptedCorrection.Should().ThrowAsync<IOException>().WithMessage("faulted receipt acceptance");

        // assert - facts remain unchanged until the original preview is confirmed
        var afterInterrupted = (await regular.ReadAsync(id, owner, TestContext.CancellationToken))!;
        afterInterrupted.Revision.Should().Be(4);
        JsonSerializer.Serialize((CharacterComposition)afterInterrupted.Character.Build!.Composition).Should().Be(originalFacts);
        ((CharacterComposition)afterInterrupted.Character.Build!.Composition).Facts!.AuthoredAdvancement!.Gains
            .Single(item => item.GainId == originalGain.GainId).Should().Be(originalGain);
        var sourceAfterRollback = (await regular.FindOperationAsync(id, owner, intent.OperationId, TestContext.CancellationToken))!
            .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
        sourceAfterRollback.CapabilityPayload.Should().Be(originalSource.CapabilityPayload);
        sourceAfterRollback.Fingerprint.Should().Be(originalSource.Fingerprint);
        sourceAfterRollback.CapabilityPayloadDigest.Should().Be(originalSource.CapabilityPayloadDigest);
        var retainedPreview = (await regular.FindOperationAsync(id, owner, correctionIntent.OperationId,
            TestContext.CancellationToken))!.Should().BeOfType<CharacterPreviewOperation>().Subject;
        retainedPreview.LifecycleState.Should().Be(CharacterEditOperationLifecycle.PreviewReady);
        retainedPreview.CapabilityPayload.Should().Be(preparedCorrection.CapabilityPayload);
        // The database commits before the acknowledgement is lost. A separate
        // owner-scoped lookup also fails, so neither error establishes the outcome.
        var lostConfirmation = new CharacterEditStore(new ConfirmationFaultFactory(options.Options), rulesets, resolver,
            NullLogger<CharacterEditStore>.Instance);
        Func<Task> unknownConfirmation = async () => await lostConfirmation.ConfirmPreviewAsync(
            afterInterrupted.Character, owner, correctionRequest, ApplyCorrection, TestContext.CancellationToken);
        await unknownConfirmation.Should().ThrowAsync<IOException>().WithMessage("faulted commit acknowledgement");
        Func<Task> failedLookup = async () => await lostConfirmation.FindOperationAsync(
            id, owner, correctionIntent.OperationId, TestContext.CancellationToken);
        await failedLookup.Should().ThrowAsync<IOException>().WithMessage("faulted owner receipt lookup");
        var acceptedCorrection = (await regular.ConfirmPreviewAsync(afterInterrupted.Character, owner, correctionRequest,
            ApplyCorrection, TestContext.CancellationToken)).Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
        acceptedCorrection.AcceptedRevision.Should().Be(5);
        acceptedCorrection.OperationId.Should().Be(correctionIntent.OperationId);
        acceptedCorrection.CapabilityPayload.Should().Be(preparedCorrection.CapabilityPayload);
        var corrected = (await regular.ReadAsync(id, owner, TestContext.CancellationToken))!;
        corrected.Revision.Should().Be(5);
        ((CharacterComposition)corrected.Character.Build!.Composition).Facts!.AuthoredAdvancement!.Gains
            .Single(item => item.GainId == originalGain.GainId).LastCorrectionOperationId.Should().Be(correctionIntent.OperationId);
        var retainedSource = (await regular.FindOperationAsync(id, owner, intent.OperationId, TestContext.CancellationToken))!
            .Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
        retainedSource.CapabilityPayload.Should().Be(originalSource.CapabilityPayload);
        retainedSource.Fingerprint.Should().Be(originalSource.Fingerprint);
        retainedSource.CapabilityPayloadDigest.Should().Be(originalSource.CapabilityPayloadDigest);
        roller.Calls.Should().Be(2, "recovery must reuse the prepared correction roll");

        // arrange - a direct physical correction also reserves a preview before acceptance
        var physicalFacts = (CharacterComposition)corrected.Character.Build.Composition;
        var physicalIntent = new AuthoredGainCorrectionPayload.RequestIntent(Guid.NewGuid(), 5, key.Content,
            originalGain.GainId, "physical-roll", 8);
        var physicalRequest = new CharacterEditOperationRequest(physicalIntent.OperationId, correctionKind, key.Content, 5,
            CharacterOperationFingerprint.Create(id, correctionKind, key.Content, 5, physicalIntent));
        var physicalValidation = CharacterCompositionValidationContext.Persisted(id, owner, "DND5E5", key.Content, 5,
            AuthoredTestPackExtensions.ExpectedSha256);
        Task<string> GeneratePhysical(CancellationToken _)
        {
            return Task.FromResult(provider.PrepareGainCorrection(physicalFacts, physicalValidation, physicalIntent, roller)
                .Serialize());
        }
        var physicalFaulty = new CharacterEditStore(new FaultFactory(options.Options, true), rulesets, resolver,
            NullLogger<CharacterEditStore>.Instance);

        // act - the direct preview commits but its acknowledgement and lookup fail
        Func<Task> unknownPhysical = async () => await physicalFaulty.PreparePreviewAsync(
            id, owner, physicalRequest, GeneratePhysical, TestContext.CancellationToken);
        await unknownPhysical.Should().ThrowAsync<CharacterOperationOutcomeUnknownException>();
        var physicalPreview = (await regular.PreparePreviewAsync(id, owner, physicalRequest, GeneratePhysical,
            TestContext.CancellationToken)).Should().BeOfType<CharacterPreviewOperation>().Subject;
        var lostPhysicalConfirmation = new CharacterEditStore(new ConfirmationFaultFactory(options.Options),
            rulesets, resolver, NullLogger<CharacterEditStore>.Instance);
        Func<Task> unknownPhysicalConfirmation = async () => await lostPhysicalConfirmation.ConfirmPreviewAsync(
            corrected.Character, owner, physicalRequest, ApplyCorrection, TestContext.CancellationToken);
        await unknownPhysicalConfirmation.Should().ThrowAsync<IOException>().WithMessage("faulted commit acknowledgement");
        Func<Task> failedPhysicalLookup = async () => await lostPhysicalConfirmation.FindOperationAsync(
            id, owner, physicalIntent.OperationId, TestContext.CancellationToken);
        await failedPhysicalLookup.Should().ThrowAsync<IOException>().WithMessage("faulted owner receipt lookup");

        // assert - retry after acceptance returns the same receipt without a draw
        var physicalReplay = (await regular.PreparePreviewAsync(id, owner, physicalRequest, GeneratePhysical,
            TestContext.CancellationToken)).Should().BeOfType<CharacterAcceptedOperationReceipt>().Subject;
        physicalReplay.AcceptedRevision.Should().Be(6);
        physicalReplay.OperationId.Should().Be(physicalIntent.OperationId);
        physicalReplay.CapabilityPayload.Should().Be(physicalPreview.CapabilityPayload);
        var physicalReopened = (await regular.ReadAsync(id, owner, TestContext.CancellationToken))!;
        physicalReopened.Revision.Should().Be(6);
        var physicalGain = ((CharacterComposition)physicalReopened.Character.Build!.Composition)
            .Facts!.AuthoredAdvancement!.Gains.Single(item => item.GainId == originalGain.GainId);
        physicalGain.LastCorrectionOperationId.Should().Be(physicalIntent.OperationId);
        physicalGain.Kind.Should().Be("physical-roll");
        physicalGain.RawInput.Should().Be(8);
        roller.Calls.Should().Be(2);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public async Task ConfirmCancelAndRead_ExposeOneConsistentTerminalState(bool sqlServer, bool cancelWins)
    {
        var sql = sqlServer ? Environment.GetEnvironmentVariable("US02B_SQL_CONNECTION") : null;
        if (sqlServer && string.IsNullOrWhiteSpace(sql))
        {
            Assert.Inconclusive("An exclusively owned SQL Server database is required for this case.");
        }
        if (sqlServer)
        {
            var connection = new SqlConnectionStringBuilder(sql)
            {
                InitialCatalog = new SqlConnectionStringBuilder(sql).InitialCatalog
                    + (cancelWins ? "_cancel_wins" : "_confirm_wins")
            };
            sql = connection.ConnectionString;
        }
        await using var environment = new IntegrationTestEnvironment();
        var builder = new IntegrationHostBuilder().WithDriverAssemblies(typeof(Us02bReceiptRaceTests).Assembly)
            .WithTestContext(TestContext).WithTestEnvironment(environment).WithAuthoredProgressionTestPack();
        await builder.WithIsolatedApplicationStorageAsync(environment.DataDirectory, TestContext.CancellationToken, sql);
        await using var host = builder.Build();
        using var client = host.CreateClient();
        using var create = await client.PostAsJsonAsync("/api/characters", new
        {
            name = "Confirm cancel race", rulesetId = "DND5E5", packId = AuthoredTestPackExtensions.Content.PackId,
            packVersion = AuthoredTestPackExtensions.Content.PackVersion,
            characterElementId = AuthoredTestPackExtensions.Content.CharacterElementId
        }, TestContext.CancellationToken);
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var id = created.RootElement.GetProperty("id").GetGuid();
        using var generation = await client.PostAsJsonAsync($"/api/characters/{id}/ability-generation",
            new { expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true },
            TestContext.CancellationToken);
        generation.StatusCode.Should().Be(HttpStatusCode.OK);
        using var scores = await client.PostAsJsonAsync($"/api/characters/{id}/ability-scores",
            new { expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { constitution = 8, intelligence = 16 } },
            TestContext.CancellationToken);
        scores.StatusCode.Should().Be(HttpStatusCode.OK);
        using var choice = await client.PostAsJsonAsync($"/api/characters/{id}/choices",
            new { expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = "test:character:authored/class", answers = new[] { "test:class:aurora" } },
            TestContext.CancellationToken);
        choice.StatusCode.Should().Be(HttpStatusCode.OK);
        var route = $"/api/characters/{id}/authored-advancement";
        using var initial = await client.GetAsync($"{route}/build", TestContext.CancellationToken);
        using var initialJson = JsonDocument.Parse(await initial.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var entry = initialJson.RootElement.GetProperty("entries")[0].GetProperty("entryId").GetGuid();
        var operation = Guid.NewGuid();
        using var preview = await client.PostAsJsonAsync($"{route}/gains/preview", new
        {
            operationId = operation, expectedRevision = 3, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 2,
            newGains = new[] { new { attainedLevel = 2, method = "application-roll", rawInput = (int?)null } }
        }, TestContext.CancellationToken);
        preview.StatusCode.Should().Be(HttpStatusCode.OK);
        using var scope = host.Services.CreateScope();
        var owner = scope.ServiceProvider.GetRequiredService<ICurrentUser>().UserId!.Value;
        var regular = scope.ServiceProvider.GetRequiredService<ICharacterEditStore>();
        var state = (await regular.ReadAsync(id, owner, TestContext.CancellationToken))!;
        var receipt = (await regular.FindOperationAsync(id, owner, operation, TestContext.CancellationToken))!;
        var request = new CharacterEditOperationRequest(operation, "dnd-authored-advancement-level-edit:v1",
            AuthoredTestPackExtensions.Content, 3, receipt.Fingerprint);
        var rulesets = scope.ServiceProvider.GetRequiredService<CharacterRulesets>();
        var resolver = scope.ServiceProvider.GetRequiredService<IPersistedCompositionContentValidatorResolver>();
        var ruleset = rulesets.GetRequired("DND5E5");
        var key = ((IRequiredCompositionContentValidation)ruleset).RequiredValidatorFor(AuthoredTestPackExtensions.Content)!;
        var provider = (AuthoredAdvancementCapabilityProvider)resolver.ResolveRequired(key, ruleset.CompositionType);
        var rules = scope.ServiceProvider.GetRequiredService<ICharacterBuildPolicyResolver>()
            .ValidatePinnedState("DND5E5", key.Content, state.Character.Build!.Composition);
        Task<Starlights.Modules.Characters.Domain.Characters.Character> Apply(
            Starlights.Modules.Characters.Domain.Characters.Character character, string payload,
            EditAcceptanceCandidate acceptance, CancellationToken _)
        {
            character.EnsureNavigation("concept", acceptance);
            character.ApplyCompositionEdit(rules, provider, AuthoredHitPointPreviewPayload.Deserialize(payload),
                acceptance, provider);
            return Task.FromResult(character);
        }
        var options = new DbContextOptionsBuilder<CharactersContext>();
        if (sqlServer) { options.UseSqlServer(sql); }
        else { options.UseSqlite($"Data Source={Path.Combine(environment.DataDirectory, "characters.db")};Pooling=False"); }
        var commitGate = new BeforeCommit();
        var winnerOptions = new DbContextOptionsBuilder<CharactersContext>(options.Options).AddInterceptors(commitGate);
        var winner = new CharacterEditStore(new TestFactory(winnerOptions.Options), rulesets, resolver,
            NullLogger<CharacterEditStore>.Instance);
        var loserFactory = new SignalingFactory(options.Options);
        var loser = new CharacterEditStore(loserFactory, rulesets, resolver, NullLogger<CharacterEditStore>.Instance);
        var winnerTask = cancelWins
            ? winner.CancelPreviewAsync(id, owner, request, TestContext.CancellationToken)
            : winner.ConfirmPreviewAsync(state.Character, owner, request, Apply, TestContext.CancellationToken);
        await commitGate.Arrived.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.CancellationToken);
        Task<CharacterOperationResult>? loserTask = null;
        try
        {
            // SQLite may synchronously wait for a writer while beginning a transaction;
            // run the competing operation off the coordinating thread.
            loserTask = Task.Run(() => cancelWins
                ? loser.ConfirmPreviewAsync(state.Character, owner, request, Apply, TestContext.CancellationToken)
                : loser.CancelPreviewAsync(id, owner, request, TestContext.CancellationToken),
                TestContext.CancellationToken);
            await loserFactory.Arrived.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.CancellationToken);
            using var read = await client.GetAsync($"{route}/build", TestContext.CancellationToken);
            read.StatusCode.Should().Be(HttpStatusCode.OK);
            using var readJson = JsonDocument.Parse(await read.Content.ReadAsStringAsync(TestContext.CancellationToken));
            readJson.RootElement.GetProperty("revision").GetInt64().Should().Be(3);
            readJson.RootElement.GetProperty("gains").GetArrayLength().Should().Be(1);
        }
        finally { commitGate.Release.TrySetResult(); }
        var winnerResult = await winnerTask;
        var loserResult = await loserTask!;
        if (cancelWins)
        {
            winnerResult.Should().BeOfType<CharacterPreviewOperation>().Which.LifecycleState
                .Should().Be(CharacterEditOperationLifecycle.PreviewCancelled);
            loserResult.Should().BeOfType<CharacterPreviewOperation>().Which.LifecycleState
                .Should().Be(CharacterEditOperationLifecycle.PreviewCancelled);
        }
        else
        {
            winnerResult.Should().BeOfType<CharacterAcceptedOperationReceipt>();
            loserResult.Should().BeOfType<CharacterAcceptedOperationReceipt>();
        }
        using var current = await client.GetAsync($"{route}/build", TestContext.CancellationToken);
        current.StatusCode.Should().Be(HttpStatusCode.OK);
        using var currentJson = JsonDocument.Parse(await current.Content.ReadAsStringAsync(TestContext.CancellationToken));
        currentJson.RootElement.GetProperty("revision").GetInt64().Should().Be(cancelWins ? 3 : 4);
        currentJson.RootElement.GetProperty("gains").GetArrayLength().Should().Be(cancelWins ? 1 : 2);
        await using var verify = new CharactersContext(options.Options);
        var row = await verify.Set<CharacterEditOperationRecord>().SingleAsync(
            item => item.OperationId == operation, TestContext.CancellationToken);
        row.RetainedAsEvidence.Should().Be(!cancelWins);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public async Task ConfirmationAgainstStandaloneBuildDeletion_RetainsAtomicEvidence(bool sqlServer, bool deleteWins)
    {
        var sql = sqlServer ? Environment.GetEnvironmentVariable("US02B_SQL_CONNECTION") : null;
        if (sqlServer && string.IsNullOrWhiteSpace(sql))
        {
            Assert.Inconclusive("An exclusively owned SQL Server database is required for this case.");
        }
        if (sqlServer)
        {
            var connection = new SqlConnectionStringBuilder(sql)
            {
                InitialCatalog = new SqlConnectionStringBuilder(sql).InitialCatalog + (deleteWins ? "_delete" : "_confirm")
            };
            sql = connection.ConnectionString;
        }
        await using var environment = new IntegrationTestEnvironment();
        var builder = new IntegrationHostBuilder().WithDriverAssemblies(typeof(Us02bReceiptRaceTests).Assembly)
            .WithTestContext(TestContext).WithTestEnvironment(environment).WithAuthoredProgressionTestPack();
        await builder.WithIsolatedApplicationStorageAsync(environment.DataDirectory, TestContext.CancellationToken, sql);
        await using var host = builder.Build();
        using var client = host.CreateClient();
        using var create = await client.PostAsJsonAsync("/api/characters", new
        {
            name = "Receipt race", rulesetId = "DND5E5", packId = AuthoredTestPackExtensions.Content.PackId,
            packVersion = AuthoredTestPackExtensions.Content.PackVersion,
            characterElementId = AuthoredTestPackExtensions.Content.CharacterElementId
        }, TestContext.CancellationToken);
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var id = created.RootElement.GetProperty("id").GetGuid();
        using var generation = await client.PostAsJsonAsync($"/api/characters/{id}/ability-generation",
            new { expectedRevision = 0, operationId = Guid.NewGuid(), method = "physical-dice", confirmReplacement = true },
            TestContext.CancellationToken);
        generation.StatusCode.Should().Be(HttpStatusCode.OK);
        using var scores = await client.PostAsJsonAsync($"/api/characters/{id}/ability-scores",
            new { expectedRevision = 1, operationId = Guid.NewGuid(), inputs = new { constitution = 8, intelligence = 16 } },
            TestContext.CancellationToken);
        scores.StatusCode.Should().Be(HttpStatusCode.OK);
        using var choice = await client.PostAsJsonAsync($"/api/characters/{id}/choices",
            new { expectedRevision = 2, operationId = Guid.NewGuid(), selectionId = "test:character:authored/class", answers = new[] { "test:class:aurora" } },
            TestContext.CancellationToken);
        choice.StatusCode.Should().Be(HttpStatusCode.OK);
        var route = $"/api/characters/{id}/authored-advancement";
        using var read = await client.GetAsync($"{route}/build", TestContext.CancellationToken);
        using var json = JsonDocument.Parse(await read.Content.ReadAsStringAsync(TestContext.CancellationToken));
        var entry = json.RootElement.GetProperty("entries")[0].GetProperty("entryId").GetGuid();
        var operation = Guid.NewGuid();
        using var preview = await client.PostAsJsonAsync($"{route}/gains/preview", new
        {
            operationId = operation, expectedRevision = 3, expectedContent = AuthoredTestPackExtensions.Content,
            entryId = entry, targetLevel = 2,
            newGains = new[] { new { attainedLevel = 2, method = "application-roll", rawInput = (int?)null } }
        }, TestContext.CancellationToken);
        preview.StatusCode.Should().Be(HttpStatusCode.OK, await preview.Content.ReadAsStringAsync(TestContext.CancellationToken));

        var options = new DbContextOptionsBuilder<CharactersContext>();
        if (sqlServer) { options.UseSqlServer(sql); }
        else { options.UseSqlite($"Data Source={Path.Combine(environment.DataDirectory, "characters.db")};Pooling=False"); }
        if (deleteWins)
        {
            using var scope = host.Services.CreateScope();
            var user = scope.ServiceProvider.GetRequiredService<ICurrentUser>().UserId!.Value;
            var regularStore = scope.ServiceProvider.GetRequiredService<ICharacterEditStore>();
            var state = (await regularStore.ReadAsync(id, user, TestContext.CancellationToken))!;
            var receipt = (await regularStore.FindOperationAsync(id, user, operation, TestContext.CancellationToken))!;
            var factory = new BeforeTransactionFactory(options.Options);
            var store = new CharacterEditStore(factory,
                scope.ServiceProvider.GetRequiredService<CharacterRulesets>(),
                scope.ServiceProvider.GetRequiredService<IPersistedCompositionContentValidatorResolver>(),
                NullLogger<CharacterEditStore>.Instance);
            var request = new CharacterEditOperationRequest(operation, "dnd-authored-advancement-level-edit:v1",
                AuthoredTestPackExtensions.Content, 3, receipt.Fingerprint);
            var applied = false;
            var confirming = store.ConfirmPreviewAsync(state.Character, user, request,
                (character, _, _, _) => { applied = true; return Task.FromResult(character); },
                TestContext.CancellationToken);
            await factory.Arrived.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.CancellationToken);
            try
            {
                var deletionOptions = new DbContextOptionsBuilder<CharactersContext>();
                if (sqlServer) { deletionOptions.UseSqlServer(sql); }
                else { deletionOptions.UseSqlite($"Data Source={Path.Combine(environment.DataDirectory, "characters.db")};Pooling=False"); }
                await using var winner = new CharactersContext(deletionOptions.Options);
                winner.Remove(await winner.Set<CharacterBuildRecord>().SingleAsync(TestContext.CancellationToken));
                await winner.SaveChangesAsync(TestContext.CancellationToken);
            }
            finally { factory.Release.TrySetResult(); }
            Func<Task> confirmAttempt = async () => await confirming;
            await confirmAttempt.Should().ThrowAsync<CharacterOperationConflictException>();
            applied.Should().BeFalse();
            await using var verifyDeleted = new CharactersContext(options.Options);
            (await verifyDeleted.Set<CharacterBuildRecord>().CountAsync(TestContext.CancellationToken)).Should().Be(0);
            (await verifyDeleted.Set<CharacterEditOperationRecord>().CountAsync(
                item => item.OperationId == operation, TestContext.CancellationToken)).Should().Be(0);
            return;
        }
        var barrier = new BeforeDeleteSave();
        options.AddInterceptors(barrier);
        await using var deletion = new CharactersContext(options.Options);
        var build = await deletion.Set<CharacterBuildRecord>().SingleAsync(TestContext.CancellationToken);
        deletion.Remove(build);
        var deleting = deletion.SaveChangesAsync(TestContext.CancellationToken);
        await barrier.Arrived.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.CancellationToken);
        try
        {
            using var confirm = await client.PostAsJsonAsync($"{route}/operations/{operation}/confirm",
                new { expectedRevision = 3, expectedContent = AuthoredTestPackExtensions.Content }, TestContext.CancellationToken);
            confirm.StatusCode.Should().Be(HttpStatusCode.OK, await confirm.Content.ReadAsStringAsync(TestContext.CancellationToken));
        }
        finally { barrier.Release.TrySetResult(); }
        Func<Task> deleteAttempt = async () => await deleting;
        await deleteAttempt.Should().ThrowAsync<DbUpdateConcurrencyException>();
        await using var verify = new CharactersContext(options.Options);
        var retained = await verify.Set<CharacterEditOperationRecord>().SingleAsync(
            item => item.OperationId == operation, TestContext.CancellationToken);
        retained.RetainedAsEvidence.Should().BeTrue();
        (await verify.Set<CharacterBuildRecord>().SingleAsync(TestContext.CancellationToken)).Revision.Should().Be(4);
        using var reopened = await client.GetAsync($"{route}/build", TestContext.CancellationToken);
        reopened.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private sealed class TestFactory(DbContextOptions<CharactersContext> options) : IDbContextFactory<CharactersContext>
    {
        public CharactersContext CreateDbContext()
        {
            return new(options);
        }
    }

    private sealed class SignalingFactory(DbContextOptions<CharactersContext> options) : IDbContextFactory<CharactersContext>
    {
        internal TaskCompletionSource Arrived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public CharactersContext CreateDbContext()
        {
            Arrived.TrySetResult();
            return new(options);
        }
    }

    private sealed class BeforeCommit : DbTransactionInterceptor
    {
        internal TaskCompletionSource Arrived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            Arrived.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            return result;
        }
    }

    private sealed class RaceBoundaries
    {
        internal TransactionStartedObserver Transactions { get; } = new();
        internal BuildCasObserver Commands { get; } = new();
    }

    private sealed class TransactionStartedObserver : DbTransactionInterceptor
    {
        private int _started;
        internal int StartedCount => _started;
        internal TaskCompletionSource StartAttempted { get; } = NewSignal();

        public override ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
            DbConnection connection, TransactionStartingEventData eventData,
            InterceptionResult<DbTransaction> result, CancellationToken cancellationToken = default)
        {
            StartAttempted.TrySetResult();
            return ValueTask.FromResult(result);
        }

        public override ValueTask<DbTransaction> TransactionStartedAsync(
            DbConnection connection, TransactionEndEventData eventData, DbTransaction transaction,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _started);
            return ValueTask.FromResult(transaction);
        }
    }

    private sealed class BuildCasObserver : DbCommandInterceptor
    {
        internal TaskCompletionSource CasAttempted { get; } = NewSignal();
        internal bool BuildCasAttempted => CasAttempted.Task.IsCompletedSuccessfully;

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("character_build", StringComparison.OrdinalIgnoreCase))
            {
                CasAttempted.TrySetResult();
            }
            return ValueTask.FromResult(result);
        }
    }

    private static TaskCompletionSource NewSignal()
    {
        return new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class BeforeTransactionFactory(DbContextOptions<CharactersContext> options)
        : IDbContextFactory<CharactersContext>
    {
        internal TaskCompletionSource Arrived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CharactersContext CreateDbContext()
        {
            return new CharactersContext(options);
        }

        public async Task<CharactersContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            Arrived.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            return new CharactersContext(options);
        }
    }

    private sealed class CountingRoller : IHitPointDieRoller
    {
        public int Calls { get; private set; }
        public int Roll(int dieSize)
        {
            Calls++;
            return Math.Min(7, dieSize);
        }
    }

    private sealed class CorrectionRaceRoller : IHitPointDieRoller
    {
        private int _calls;
        public int Calls => _calls;

        public int Roll(int dieSize)
        {
            return Math.Min(Interlocked.Increment(ref _calls) == 1 ? 4 : 7, dieSize);
        }
    }

    private sealed class FaultFactory(DbContextOptions<CharactersContext> options, bool commitFault)
        : IDbContextFactory<CharactersContext>
    {
        private int _created;
        public CharactersContext CreateDbContext()
        {
            var count = Interlocked.Increment(ref _created);
            var builder = new DbContextOptionsBuilder<CharactersContext>(options);
            if (commitFault && count == 2) { builder.AddInterceptors(new LostCommit()); }
            if (commitFault && count == 3) { builder.AddInterceptors(new LostLookup()); }
            if (!commitFault) { builder.AddInterceptors(new FailedAcceptance()); }
            return new CharactersContext(builder.Options);
        }
    }

    private sealed class ConfirmationFaultFactory(DbContextOptions<CharactersContext> options)
        : IDbContextFactory<CharactersContext>
    {
        private int _created;

        public CharactersContext CreateDbContext()
        {
            var count = Interlocked.Increment(ref _created);
            var builder = new DbContextOptionsBuilder<CharactersContext>(options);
            if (count == 1) { builder.AddInterceptors(new LostCommit()); }
            if (count == 2) { builder.AddInterceptors(new LostLookup()); }
            return new CharactersContext(builder.Options);
        }
    }

    private sealed class LostCommit : DbTransactionInterceptor
    {
        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            throw new IOException("faulted commit acknowledgement");
        }
    }

    private sealed class LostLookup : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            throw new IOException("faulted owner receipt lookup");
        }
    }

    private sealed class FailedAcceptance : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("character_edit_operations", StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("faulted receipt acceptance");
            }
            return ValueTask.FromResult(result);
        }
    }

    private sealed class BeforeDeleteSave : SaveChangesInterceptor
    {
        internal TaskCompletionSource Arrived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Arrived.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            return result;
        }
    }
}

using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Identity.Features.Antiforgery;
using Starlights.Modules.Identity.Features.SignIn;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Integration.Tests;

[TestClass]
[DoNotParallelize]
public sealed class FighterChoiceIntegrationTests(TestContext testContext)
{
    private const string Password = "Character-fixture-only-42!";
    private const string Selection = "srd521:character:default/class";
    private const string Fighter = "srd521:class:fighter";
    private string _directory = null!;
    private CharacterApplicationFactory _factory = null!;

    [TestInitialize]
    public async Task Initialize()
    {
        _directory = CharacterTestStorage.CreateDirectory("FighterChoice");
        _factory = new(_directory);
        await _factory.InitializeAsync(testContext.CancellationToken);
        using var scope = _factory.Services.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountAdministration>();
        await accounts.CreateAsync("owner", Password, testContext.CancellationToken);
        await accounts.CreateAsync("other", Password, testContext.CancellationToken);
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        await _factory.DisposeAsync();
        Directory.Delete(_directory, recursive: true);
    }

    [TestMethod]
    public async Task PendingChoice_ReplaysBeforeRevisionAndResolvesOnRealConstitution()
    {
        using var owner = await SignIn("owner");
        var id = await Create(owner);
        await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(0, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        var request = new RecordCharacterChoiceRequest(1, Guid.NewGuid(), Selection, [Fighter]);
        var accepted = await Action(owner, id, "choices", request);
        accepted.AcceptedRevision.Should().Be(2);
        accepted.SheetReady.Should().BeFalse();
        accepted.Sheet.Should().BeNull();
        accepted.ReadinessIssues.Should().Contain(issue => issue.Code == "constitution-unresolved");
        var stored = await ReadStored(id);
        stored.Revision.Should().Be(2);
        stored.ReceiptCount.Should().Be(2);
        stored.Sheet.Should().BeNull();
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(stored.Composition));
        facts.Choices[Selection].Should().Equal(Fighter);
        var entry = facts.Advancement!.Entries.Should().ContainSingle().Subject;
        var gain = facts.Advancement.HitPointGains.Should().ContainSingle().Subject;
        entry.ClassLevel.Should().Be(1);
        gain.EntryId.Should().Be(entry.EntryId);
        gain.Role.Should().Be(FighterAdvancementFacts.HitPointGainRole.PrimaryStarting);
        gain.Method.Should().Be(FighterAdvancementFacts.HitPointGainMethod.Starting);
        gain.RawInput.Should().Be(10);
        gain.State.Should().Be(FighterAdvancementFacts.HitPointGainState.Pending);
        gain.AcceptedBase.Should().BeNull();
        gain.ConstitutionModifierAtGain.Should().BeNull();

        var replay = await Action(owner, id, "choices", request);
        replay.AcceptedRevision.Should().Be(2);
        (await ReadStored(id)).Should().Be(stored);

        var resolved = await Action(owner, id, "ability-scores",
            new AssignCharacterAbilitiesRequest(2, Guid.NewGuid(), new() { ["constitution"] = 10 }));
        resolved.AcceptedRevision.Should().Be(3);
        var after = await ReadStored(id);
        var afterFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(after.Composition));
        var resolvedGain = afterFacts.Advancement!.HitPointGains.Should().ContainSingle().Subject;
        resolvedGain.GainId.Should().Be(gain.GainId);
        resolvedGain.State.Should().Be(FighterAdvancementFacts.HitPointGainState.Accepted);
        resolvedGain.ConstitutionModifierAtGain.Should().Be(0);
        resolvedGain.AcceptedBase.Should().Be(10);
        var lateReplay = await Action(owner, id, "choices", request);
        lateReplay.AcceptedRevision.Should().Be(2);
        lateReplay.Revision.Should().Be(3);
        (await ReadStored(id)).Should().Be(after);

        var unresolvedAgain = await Action(owner, id, "ability-scores",
            new AssignCharacterAbilitiesRequest(3, Guid.NewGuid(), new()));
        unresolvedAgain.SheetReady.Should().BeFalse();
        unresolvedAgain.Sheet.Should().BeNull();
        var reset = await ReadStored(id);
        reset.Sheet.Should().BeNull();
        var retained = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(reset.Composition))
            .Advancement!.HitPointGains.Single();
        retained.Should().Be(resolvedGain);

        await _factory.DisposeAsync();
        _factory = new(_directory);
        await _factory.InitializeAsync(testContext.CancellationToken);
        using var reopened = await SignIn("owner");
        using var response = await reopened.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadStored(id)).Should().Be(reset);
    }

    [TestMethod]
    public async Task ResolvedConstitution_ChoiceCommitsRealGainWithItsOwnReceipt()
    {
        using var owner = await SignIn("owner");
        var id = await Create(owner);
        await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(0, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        await Action(owner, id, "ability-scores",
            new AssignCharacterAbilitiesRequest(1, Guid.NewGuid(), new() { ["constitution"] = 14 }));
        var result = await Action(owner, id, "choices",
            new RecordCharacterChoiceRequest(2, Guid.NewGuid(), Selection, [Fighter]));
        result.AcceptedRevision.Should().Be(3);
        var stored = await ReadStored(id);
        stored.ReceiptCount.Should().Be(3);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(stored.Composition));
        var gain = facts.Advancement!.HitPointGains.Should().ContainSingle().Subject;
        gain.State.Should().Be(FighterAdvancementFacts.HitPointGainState.Accepted);
        gain.ConstitutionModifierAtGain.Should().Be(2);
        gain.AcceptedBase.Should().Be(12);
    }

    [TestMethod]
    public async Task RejectedAndUnauthorizedChoices_LeaveAllFactsAndReceiptsUnchanged()
    {
        using var owner = await SignIn("owner");
        using var other = await SignIn("other");
        var id = await Create(owner);
        var before = await ReadStored(id);
        var valid = new RecordCharacterChoiceRequest(0, Guid.NewGuid(), Selection, [Fighter]);
        using (var hidden = await Write(other, $"/api/characters/{id}/choices", valid))
            hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using (var anonymous = _factory.Browser())
        using (var unauthenticated = await anonymous.PostAsJsonAsync($"/api/characters/{id}/choices", valid, testContext.CancellationToken))
            unauthenticated.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using (var invalid = await Write(owner, $"/api/characters/{id}/choices", valid with { Answers = ["not-an-option"] }))
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using (var stale = await Write(owner, $"/api/characters/{id}/choices", valid with { ExpectedRevision = 1 }))
            stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadStored(id)).Should().Be(before);

        await Action(owner, id, "choices", valid);
        var accepted = await ReadStored(id);
        using (var changed = await Write(owner, $"/api/characters/{id}/choices", valid with { Answers = [] }))
            changed.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using (var remove = await Write(owner, $"/api/characters/{id}/choices",
            new RecordCharacterChoiceRequest(1, Guid.NewGuid(), Selection, [])))
            remove.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadStored(id)).Should().Be(accepted);
    }

    [TestMethod]
    public async Task ConcurrentIdenticalOperation_HasOneReceiptAndOneStableEntry()
    {
        await UseGatedStore();
        using var owner = await SignIn("owner");
        var id = await Create(owner);
        var request = new RecordCharacterChoiceRequest(0, Guid.NewGuid(), Selection, [Fighter]);
        var sends = Task.WhenAll(
            Write(owner, $"/api/characters/{id}/choices", request),
            Write(owner, $"/api/characters/{id}/choices", request));
        await _gate!.BothCandidates.Task.WaitAsync(TimeSpan.FromSeconds(20), testContext.CancellationToken);
        _gate.Release.TrySetResult();
        var responses = await sends;
        foreach (var response in responses)
        {
            using (response)
            {
                response.StatusCode.Should().Be(HttpStatusCode.OK,
                    await response.Content.ReadAsStringAsync(testContext.CancellationToken));
                var result = await response.Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken);
                result!.AcceptedRevision.Should().Be(1);
            }
        }

        var stored = await ReadStored(id);
        stored.Revision.Should().Be(1);
        stored.ReceiptCount.Should().Be(1);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(stored.Composition));
        facts.Advancement!.Entries.Should().ContainSingle();
        facts.Advancement.HitPointGains.Should().ContainSingle();
        facts.Receipts.Should().BeEmpty();
        _gate.CandidateEntries.Should().HaveCount(2).And.OnlyHaveUniqueItems();
        _gate.CandidateEntries.Should().Contain(facts.Advancement.Entries[0].EntryId);
        var gain = facts.Advancement.HitPointGains[0];
        gain.State.Should().Be(FighterAdvancementFacts.HitPointGainState.Accepted);
        gain.AcceptedBase.Should().Be(10 + gain.ConstitutionModifierAtGain);
    }

    [TestMethod]
    public async Task ConcurrentDifferentOperations_OneWinsWithoutPartialMutation()
    {
        await UseGatedStore();
        using var owner = await SignIn("owner");
        var id = await Create(owner);
        var first = new RecordCharacterChoiceRequest(0, Guid.NewGuid(), Selection, [Fighter]);
        var second = first with { OperationId = Guid.NewGuid() };
        var sends = Task.WhenAll(
            Write(owner, $"/api/characters/{id}/choices", first),
            Write(owner, $"/api/characters/{id}/choices", second));
        await _gate!.BothCandidates.Task.WaitAsync(TimeSpan.FromSeconds(20), testContext.CancellationToken);
        _gate.Release.TrySetResult();
        var responses = await sends;
        try
        {
            responses.Select(response => response.StatusCode)
                .Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.Conflict]);
        }
        finally
        {
            foreach (var response in responses) response.Dispose();
        }

        var stored = await ReadStored(id);
        stored.Revision.Should().Be(1);
        stored.ReceiptCount.Should().Be(1);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(stored.Composition));
        facts.Choices[Selection].Should().Equal(Fighter);
        facts.Advancement!.Entries.Should().ContainSingle();
        facts.Advancement.HitPointGains.Should().ContainSingle();
        facts.Receipts.Should().BeEmpty();
        _gate.CandidateEntries.Should().HaveCount(2).And.OnlyHaveUniqueItems();
        _gate.CandidateEntries.Should().Contain(facts.Advancement.Entries[0].EntryId);
    }

    [TestMethod]
    public async Task PreAcceptanceFailure_DoesNotPersistCandidate()
    {
        await UseGatedStore(fail: true);
        using var owner = await SignIn("owner");
        var id = await Create(owner);
        var before = await ReadStored(id);
        using var response = await Write(owner, $"/api/characters/{id}/choices",
            new RecordCharacterChoiceRequest(0, Guid.NewGuid(), Selection, [Fighter]));
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await ReadStored(id)).Should().Be(before);
    }

    [TestMethod]
    public async Task AcceptanceTransactionFailure_RollsBackChoiceEntryGainAndReceipt()
    {
        await _factory.DisposeAsync();
        var failure = new CharacterPersistenceTests.FailingInsertInterceptor();
        _factory = new(_directory, configure: services =>
            services.ConfigureDbContext<CharactersContext>((_, options) => options.AddInterceptors(failure)));
        await _factory.InitializeAsync(testContext.CancellationToken);
        using var owner = await SignIn("owner");
        var id = await Create(owner);
        var before = await ReadStored(id);
        var request = new RecordCharacterChoiceRequest(0, Guid.NewGuid(), Selection, [Fighter]);

        failure.FailNextInsert = true;
        using var response = await Write(owner, $"/api/characters/{id}/choices", request);

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        failure.FailNextInsert.Should().BeFalse();
        var after = await ReadStored(id);
        after.Should().Be(before);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(after.Composition));
        facts.Choices.Should().NotContainKey(Selection);
        facts.Advancement!.Entries.Should().BeEmpty();
        facts.Advancement.HitPointGains.Should().BeEmpty();

        var retry = await Action(owner, id, "choices", request);
        retry.AcceptedRevision.Should().Be(1);
        var accepted = await ReadStored(id);
        accepted.Revision.Should().Be(1);
        accepted.ReceiptCount.Should().Be(1);
    }

    [TestMethod]
    public async Task CalculationFailure_LeavesAcceptedChoiceAndReceiptDurable()
    {
        await _factory.DisposeAsync();
        var calculation = new ControlledCharacterCalculation(fail: true);
        calculation.Release.TrySetResult();
        _factory = new(_directory, configure: services => services.AddSingleton<ICharacterSheetCalculation>(calculation));
        await _factory.InitializeAsync(testContext.CancellationToken);
        using var owner = await SignIn("owner");
        var id = await Create(owner);
        var request = new RecordCharacterChoiceRequest(0, Guid.NewGuid(), Selection, [Fighter]);
        var response = await Action(owner, id, "choices", request);
        response.Status.Should().Be("failed");
        response.AcceptedRevision.Should().Be(1);
        response.Sheet.Should().BeNull();
        var stored = await ReadStored(id);
        stored.Revision.Should().Be(1);
        stored.ReceiptCount.Should().Be(1);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(stored.Composition));
        facts.Choices[Selection].Should().Equal(Fighter);
        facts.Advancement!.Entries.Should().ContainSingle();
        facts.Advancement.HitPointGains.Should().ContainSingle();
        var replay = await Action(owner, id, "choices", request);
        replay.AcceptedRevision.Should().Be(1);
        (await ReadStored(id)).Should().Be(stored);
    }

    [TestMethod]
    public async Task OldPinnedChoice_RetainsExistingFactsWithoutAdvancement()
    {
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1", PackVersion = "0.2.0",
            CharacterElementId = "srd521:character:default"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        var result = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), Selection, [Fighter]));
        result.AcceptedRevision.Should().Be(1);
        var stored = await ReadStored(id);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(stored.Composition));
        facts.Choices[Selection].Should().Equal(Fighter);
        facts.Advancement.Should().BeNull();
        stored.ReceiptCount.Should().Be(1);
    }

    private AcceptanceGate? _gate;

    private async Task UseGatedStore(bool fail = false)
    {
        await _factory.DisposeAsync();
        _gate = new AcceptanceGate(fail);
        _factory = new(_directory, configure: services =>
        {
            services.RemoveAll<ICharacterEditStore>();
            services.AddScoped<ICharacterEditStore>(provider =>
                new GatedStore(ActivatorUtilities.CreateInstance<CharacterEditStore>(provider), _gate));
        });
        await _factory.InitializeAsync(testContext.CancellationToken);
    }

    private sealed class AcceptanceGate(bool fail)
    {
        private int _arrivals;
        public TaskCompletionSource BothCandidates { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public System.Collections.Concurrent.ConcurrentBag<string> CandidateEntries { get; } = [];

        public async Task WaitAsync(Character character, CancellationToken cancellationToken)
        {
            if (fail) throw new InvalidOperationException("Injected failure before acceptance.");
            CandidateEntries.Add(BuildRules.Facts(character.Build!.Composition).Advancement!.Entries.Single().EntryId);
            if (Interlocked.Increment(ref _arrivals) == 2) BothCandidates.TrySetResult();
            await Release.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
        }
    }

    private sealed class GatedStore(ICharacterEditStore inner, AcceptanceGate gate) : ICharacterEditStore
    {
        public Task<CharacterEditState?> ReadAsync(Guid characterId, Guid ownerId, CancellationToken cancellationToken)
            => inner.ReadAsync(characterId, ownerId, cancellationToken);

        public Task<CharacterAcceptedOperation?> FindOperationAsync(Guid characterId, Guid ownerId, Guid operationId, CancellationToken cancellationToken)
            => inner.FindOperationAsync(characterId, ownerId, operationId, cancellationToken);

        public async Task<bool> AcceptAsync(Character character, long expectedRevision, Guid operationId, string fingerprint, CancellationToken cancellationToken)
        {
            await gate.WaitAsync(character, cancellationToken);
            return await inner.AcceptAsync(character, expectedRevision, operationId, fingerprint, cancellationToken);
        }

        public Task CompleteAsync(Guid characterId, long revision, Guid operationId, string? sheet, string? failure, CancellationToken cancellationToken)
            => inner.CompleteAsync(characterId, revision, operationId, sheet, failure, cancellationToken);

        public Task FailInterruptedAsync(CancellationToken cancellationToken) => inner.FailInterruptedAsync(cancellationToken);
    }

    private async Task<HttpClient> SignIn(string username)
    {
        var browser = _factory.Browser();
        using var response = await Write(browser, "/api/identity/sign-in",
            new SignInRequest { Username = username, Password = Password });
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        return browser;
    }

    private async Task<Guid> Create(HttpClient browser)
    {
        using var response = await Write(browser, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = "1.0.0",
            CharacterElementId = "srd521:character:default", Name = "Fighter"
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created,
            await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
    }

    private async Task<CharacterBuildResponse> Action(HttpClient browser, Guid id, string action, ICharacterEditRequest body)
    {
        using var response = await Write(browser, $"/api/characters/{id}/{action}", body);
        response.StatusCode.Should().Be(HttpStatusCode.OK,
            await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken))!;
    }

    private async Task<HttpResponseMessage> Write(HttpClient browser, string path, object body)
    {
        var token = await browser.GetFromJsonAsync<AntiforgeryResponse>("/api/identity/antiforgery",
            testContext.CancellationToken) ?? throw new InvalidOperationException("Missing antiforgery token.");
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add(token.HeaderName, token.RequestToken);
        return await browser.SendAsync(request, testContext.CancellationToken);
    }

    private async Task<Stored> ReadStored(Guid id)
    {
        await using var context = await _factory.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken);
        var characterId = new CharacterId(id);
        var record = await context.Set<CharacterBuildRecord>().SingleAsync(row => row.CharacterId == characterId,
            testContext.CancellationToken);
        var count = await context.Set<CharacterEditOperationRecord>().CountAsync(row => row.CharacterId == characterId,
            testContext.CancellationToken);
        return new(record.Composition, record.Revision, count, record.Sheet);
    }

    private sealed record Stored(string Composition, long Revision, int ReceiptCount, string? Sheet);
}

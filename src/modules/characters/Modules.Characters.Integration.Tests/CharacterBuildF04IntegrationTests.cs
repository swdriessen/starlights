using System.Security.Claims;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;
using Starlights.Modules.Characters.Integration.Tests.Fixtures;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Identity.Features.Antiforgery;
using Starlights.Modules.Identity.Features.SignIn;
using Starlights.RuleSets.DND5E5.Abilities;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.Modules.Characters.Integration.Tests;

[TestClass]
[DoNotParallelize]
public sealed class CharacterBuildF04IntegrationTests(TestContext testContext)
{
    private const string Password = "Character-fixture-only-42!";
    private const string FixturePackId = "fixture-f04";
    private const string FixtureVersion = "1.0.0";
    private const string CharacterElementId = "fixture:character:root";
    private string _directory = null!;
    private CharacterApplicationFactory _factory = null!;

    [TestInitialize]
    public async Task Initialize()
    {
        _directory = CharacterTestStorage.CreateDirectory("CharacterBuildF04");
        _factory = new(_directory, f04Fixture: true);
        await _factory.InitializeAsync(testContext.CancellationToken);
        await CreateAccount(_factory, "owner");
        await CreateAccount(_factory, "other");
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        await _factory.DisposeAsync();
        Directory.Delete(_directory, recursive: true);
    }

    [TestMethod]
    public async Task NavigationDetailsSourceAndOptionEdits_AreAtomicPinnedAndDurableAcrossRestart()
    {
        using var owner = await SignIn(_factory, "owner");
        var id = await CreateFixture(owner);
        var initial = await Build(owner, id);

        initial.Content.Should().Be(new CharacterBuildContentResponse(FixturePackId, FixtureVersion, CharacterElementId));
        initial.Stages.Select(stage => stage.Id).Should().Equal("concept", "origin", "class", "abilities", "equipment", "review");
        initial = await Action(owner, id, "ability-scores", new AssignCharacterAbilitiesRequest(
            initial.Revision, Guid.NewGuid(), new() { ["a"] = 12 }));
        initial.Navigation.Should().Be(new CharacterNavigationResponse("concept", "available",
            new CharacterDetailsResponse(null, null, null, null)));
        initial.Selections.Single(selection => selection.Id.EndsWith("/browse", StringComparison.Ordinal))
            .Options.Select(option => (option.Name, option.Eligibility.State))
            .Should().BeEquivalentTo([
                ("Silverleaf", "eligible"), ("Silverglass", "eligible"), ("Copper", "unmet"), ("Azure", "unresolved")
            ]);
        initial.BuildComplete.Should().BeFalse();
        initial.SheetReady.Should().BeTrue();

        var unchanged = initial;
        foreach (var stage in initial.Stages)
        {
            unchanged = await Action(owner, id, "navigation",
                new SaveCharacterNavigationRequest(unchanged.Revision, Guid.NewGuid(), stage.Id));
            unchanged.Navigation.LastStageId.Should().Be(stage.Id);
        }

        unchanged = await Action(owner, id, "details", new SaveCharacterDetailsRequest(
            unchanged.Revision, Guid.NewGuid(), string.Empty, null, "private-detail", null));
        unchanged.Navigation.Details.Should().Be(new CharacterDetailsResponse(string.Empty, null, "private-detail", null));
        unchanged = await Action(owner, id, "sources", new SetCharacterSourcesRequest(
            unchanged.Revision, Guid.NewGuid(), ["source:one"]));
        unchanged.Sources.Should().ContainSingle(source => source.Id == "source:one" && source.Selected);
        unchanged.Sources.Should().ContainSingle(source => source.Id == "source:two" && !source.Selected);
        unchanged.Selections.Single(selection => selection.Id.EndsWith("/browse", StringComparison.Ordinal))
            .Options.Select(option => option.Name).Should().Contain("Silverleaf").And.NotContain("Silverglass");

        var extra = unchanged.CharacterOptionGroups.Single(group => group.Id == "general").Offers.Single(offer => offer.Id == "extra");
        extra.EffectiveEnabled.Should().BeTrue();
        unchanged = await Action(owner, id, "character-options",
            new SetCharacterOptionRequest(unchanged.Revision, Guid.NewGuid(), "extra", false));
        unchanged.CharacterOptionGroups.Single(group => group.Id == "general").Offers.Single(offer => offer.Id == "extra")
            .EffectiveEnabled.Should().BeFalse();
        unchanged = await Action(owner, id, "character-options",
            new SetCharacterOptionRequest(unchanged.Revision, Guid.NewGuid(), "extra", null));
        unchanged.CharacterOptionGroups.Single(group => group.Id == "general").Offers.Single(offer => offer.Id == "extra")
            .EffectiveEnabled.Should().BeTrue();

        var beforeRestart = await StoredState(id);
        beforeRestart.NavigationJson.Should().Contain("\"version\":1").And.Contain("\"lastStageId\":\"review\"");
        beforeRestart.Revision.Should().Be(11);
        beforeRestart.OperationCount.Should().Be(11);
        beforeRestart.PackId.Should().Be(FixturePackId);
        beforeRestart.PackVersion.Should().Be(FixtureVersion);

        await Restart(withFixture: true);
        using var reopened = await SignIn(_factory, "owner");
        var restored = await Build(reopened, id);
        restored.Content.Should().Be(new CharacterBuildContentResponse(FixturePackId, FixtureVersion, CharacterElementId));
        restored.Navigation.Should().Be(unchanged.Navigation);
        restored.Sources.Should().BeEquivalentTo(unchanged.Sources);
        restored.CharacterOptionGroups.Should().BeEquivalentTo(unchanged.CharacterOptionGroups);
        restored.Revision.Should().Be(unchanged.Revision);
    }

    [TestMethod]
    public async Task RejectedWritesAndConflicts_KeepFactsNavigationRevisionAndReceiptsUnchanged()
    {
        using var owner = await SignIn(_factory, "owner");
        var id = await CreateFixture(owner);
        var start = await Build(owner, id);
        var acceptedRequest = new SaveCharacterDetailsRequest(start.Revision, Guid.NewGuid(),
            "secret player detail", null, null, null);
        var accepted = await Action(owner, id, "details", acceptedRequest);
        accepted.AcceptedRevision.Should().Be(1);
        var retry = await Action(owner, id, "details", acceptedRequest);
        retry.AcceptedRevision.Should().Be(1);

        var expected = await StoredState(id);
        var badRequests = new (string Path, object Body)[]
        {
            ("navigation", new SaveCharacterNavigationRequest(expected.Revision, Guid.NewGuid(), "unknown-stage")),
            ("details", new SaveCharacterDetailsRequest(expected.Revision, Guid.NewGuid(), new string('x', 4001), null, null, null)),
            ("sources", new SetCharacterSourcesRequest(expected.Revision, Guid.NewGuid(), ["source:one", "source:one"])),
            ("sources", new SetCharacterSourcesRequest(expected.Revision, Guid.NewGuid(), ["source:not-authorized"])),
            ("character-options", new SetCharacterOptionRequest(expected.Revision, Guid.NewGuid(), "not-offered", true))
        };
        foreach (var (path, body) in badRequests)
        {
            using var invalid = await Write(owner, $"/api/characters/{id}/{path}", body);
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await StoredState(id)).Should().Be(expected);
        }

        var stale = new SaveCharacterNavigationRequest(0, Guid.NewGuid(), "origin");
        using var staleResponse = await Write(owner, $"/api/characters/{id}/navigation", stale);
        await AssertConflict(staleResponse, "character.revision-conflict",
            "urn:starlights:character:revision-conflict", "secret player detail");
        (await StoredState(id)).Should().Be(expected);

        using var changedRetry = await Write(owner, $"/api/characters/{id}/details",
            acceptedRequest with { Concept = "changed player detail" });
        await AssertConflict(changedRetry, "character.revision-conflict",
            "urn:starlights:character:revision-conflict", "secret player detail");
        (await StoredState(id)).Should().Be(expected);

        using var anonymous = _factory.Browser();
        using var unauthorized = await anonymous.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        unauthorized.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var missing = await owner.GetAsync($"/api/characters/{Guid.NewGuid()}/build", testContext.CancellationToken);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var other = await SignIn(_factory, "other");
        using var hiddenRead = await other.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        hiddenRead.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var hiddenWrite = await Write(other, $"/api/characters/{id}/navigation",
            new SaveCharacterNavigationRequest(expected.Revision, Guid.NewGuid(), "origin"));
        hiddenWrite.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await StoredState(id)).Should().Be(expected);
    }

    [TestMethod]
    [DataRow("missing")]
    [DataRow("null")]
    [DataRow("unknown")]
    [DataRow("unknown-override")]
    [DataRow("null-option-overrides")]
    public async Task MissingPinAndUnsupportedBinding_UseDifferentOwnerVisibleConflicts(string invalidState)
    {
        using var owner = await SignIn(_factory, "owner");
        var id = await CreateFixture(owner);
        await SetSourceState(id, invalidState);
        var before = await StoredState(id);

        await Restart(withFixture: false);
        using var reopened = await SignIn(_factory, "owner");
        using var missingDetails = await reopened.GetAsync($"/api/characters/{id}", testContext.CancellationToken);
        await AssertConflict(missingDetails, "character.content-unavailable",
            "urn:starlights:character:content-unavailable", "Synthetic");
        using var missing = await reopened.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        await AssertConflict(missing, "character.content-unavailable",
            "urn:starlights:character:content-unavailable", "private-detail");
        using var missingEdit = await Write(reopened, $"/api/characters/{id}/details",
            new SaveCharacterDetailsRequest(before.Revision, Guid.NewGuid(), null, null, null, null));
        await AssertConflict(missingEdit, "character.content-unavailable",
            "urn:starlights:character:content-unavailable", "private-detail");
        (await StoredState(id)).Should().Be(before);
        using var other = await SignIn(_factory, "other");
        using var hiddenDetails = await other.GetAsync($"/api/characters/{id}", testContext.CancellationToken);
        hiddenDetails.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var hidden = await other.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await StoredState(id)).Should().Be(before);

        await _factory.DisposeAsync();
        _factory = new(_directory, testRuleset: true);
        await _factory.InitializeAsync(testContext.CancellationToken);
        using var testOwner = await SignIn(_factory, "owner");
        var unsupportedId = await Create(testOwner, new() { RulesetId = "TEST", Name = "Private Unsupported" });
        var unsupportedBefore = await StoredState(unsupportedId);
        using var unsupported = await testOwner.GetAsync($"/api/characters/{unsupportedId}/build", testContext.CancellationToken);
        await AssertConflict(unsupported, "character.build-unsupported",
            "urn:starlights:character:build-unsupported", "Private Unsupported");
        using var unsupportedEdit = await Write(testOwner, $"/api/characters/{unsupportedId}/navigation",
            new SaveCharacterNavigationRequest(0, Guid.NewGuid(), "origin"));
        await AssertConflict(unsupportedEdit, "character.build-unsupported",
            "urn:starlights:character:build-unsupported", "Private Unsupported");
        (await StoredState(unsupportedId)).Should().Be(unsupportedBefore);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("[]")]
    [DataRow("null")]
    [DataRow("""{"version":2,"lastStageId":"origin","details":{"concept":null,"appearance":null,"personality":null,"backstory":null}}""")]
    [DataRow("""{"version":1,"version":1,"lastStageId":"origin","details":{"concept":null,"appearance":null,"personality":null,"backstory":null}}""")]
    [DataRow("""{"version":1,"lastStageId":"origin"}""")]
    [DataRow("""{"version":1,"lastStageId":null,"details":{"concept":null,"appearance":null,"personality":null,"backstory":null}}""")]
    [DataRow("""{"version":1,"lastStageId":"origin","details":null}""")]
    [DataRow("""{"version":1,"lastStageId":"origin","details":{"concept":null,"appearance":null,"personality":null}}""")]
    [DataRow("""{"version":1,"lastStageId":"origin","details":{"concept":null,"appearance":null,"personality":null,"backstory":null,"extra":true}}""")]
    [DataRow("""{"version":1,"lastStageId":"origin","details":{"concept":42,"appearance":null,"personality":null,"backstory":null}}""")]
    public async Task InvalidNavigationJson_IsNotRepairedAndReturnsSafeSavedStateConflict(string json)
    {
        using var owner = await SignIn(_factory, "owner");
        var id = await CreateFixture(owner);
        var starting = await Build(owner, id);
        var acceptedRequest = new SaveCharacterDetailsRequest(starting.Revision, Guid.NewGuid(),
            "persisted navigation detail", null, null, null);
        await Action(owner, id, "details", acceptedRequest);
        var database = _factory.Services.GetRequiredService<IDbContextFactory<CharactersContext>>();
        await using (var context = await database.CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            record.NavigationJson = json;
            await context.SaveChangesAsync(testContext.CancellationToken);
        }

        var corrupted = await CaptureRawState(id);
        using var other = await SignIn(_factory, "other");
        using var hidden = await other.GetAsync($"/api/characters/{id}", testContext.CancellationToken);
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var response = await owner.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        await AssertConflict(response, "character.saved-state-invalid",
            "urn:starlights:character:saved-state-invalid", "persisted navigation detail");
        (await CaptureRawState(id)).Should().Be(corrupted);
        using var details = await owner.GetAsync($"/api/characters/{id}", testContext.CancellationToken);
        await AssertConflict(details, "character.saved-state-invalid",
            "urn:starlights:character:saved-state-invalid", "persisted navigation detail");
        (await CaptureRawState(id)).Should().Be(corrupted);
        using var replay = await Write(owner, $"/api/characters/{id}/details", acceptedRequest);
        await AssertConflict(replay, "character.saved-state-invalid",
            "urn:starlights:character:saved-state-invalid", "persisted navigation detail");
        (await CaptureRawState(id)).Should().Be(corrupted);
        using var edit = await Write(owner, $"/api/characters/{id}/navigation",
            new SaveCharacterNavigationRequest(1, Guid.NewGuid(), "origin"));
        await AssertConflict(edit, "character.saved-state-invalid",
            "urn:starlights:character:saved-state-invalid", "persisted navigation detail");
        (await CaptureRawState(id)).Should().Be(corrupted);
    }

    [TestMethod]
    public async Task NonTextNavigationStorage_IsSafeOwnerConflictWithoutMutation()
    {
        using var owner = await SignIn(_factory, "owner");
        using var other = await SignIn(_factory, "other");
        var id = await CreateFixture(owner);
        var initial = await Build(owner, id);
        var replay = new SaveCharacterDetailsRequest(initial.Revision, Guid.NewGuid(),
            "persisted navigation detail", null, null, null);
        await Action(owner, id, "details", replay);
        await CorruptColumn(id, "character_build", "navigation_json", new byte[] { 0x37 });
        var state = await CaptureRawState(id);
        await AssertInvalidSavedStateSurfaces(owner, other, id, replay, 1, "persisted navigation detail", state);
    }

    [TestMethod]
    [DataRow("composition-empty")]
    [DataRow("composition-wrong-storage-type")]
    [DataRow("composition-null-json")]
    [DataRow("composition-wrong-root")]
    [DataRow("composition-null-build")]
    [DataRow("composition-duplicate-property")]
    [DataRow("composition-unknown-property")]
    [DataRow("composition-wrong-facts-type")]
    public async Task MalformedCompositionJson_IsSafeOwnerConflictWithoutMutation(string invalidState)
    {
        using var owner = await SignIn(_factory, "owner");
        using var other = await SignIn(_factory, "other");
        var id = await CreateFixture(owner);
        var initial = await Build(owner, id);
        var replay = new SaveCharacterDetailsRequest(initial.Revision, Guid.NewGuid(),
            "persisted composition detail", null, null, null);
        await Action(owner, id, "details", replay);

        if (invalidState == "composition-empty")
        {
            await CorruptColumn(id, "character_build", "composition", string.Empty);
        }
        else if (invalidState == "composition-wrong-storage-type")
        {
            await CorruptColumn(id, "character_build", "composition", new byte[] { 0x37 });
        }
        else
        {
            var before = await StoredState(id);
            var json = JsonNode.Parse(before.Composition)?.AsObject()
                ?? throw new InvalidOperationException("The saved composition is not an object.");
            switch (invalidState)
            {
                case "composition-null-json":
                    await CorruptColumn(id, "character_build", "composition", "null");
                    break;
                case "composition-wrong-root":
                    await CorruptColumn(id, "character_build", "composition", "[]");
                    break;
                case "composition-null-build":
                    json["Build"] = null;
                    await CorruptColumn(id, "character_build", "composition", json.ToJsonString());
                    break;
                case "composition-duplicate-property":
                    await CorruptColumn(id, "character_build", "composition",
                        before.Composition.Insert(1, "\"Build\":{\"Stage\":\"awaiting-choices\"},"));
                    break;
                case "composition-unknown-property":
                    json["Unexpected"] = true;
                    await CorruptColumn(id, "character_build", "composition", json.ToJsonString());
                    break;
                case "composition-wrong-facts-type":
                    json["Facts"] = 42;
                    await CorruptColumn(id, "character_build", "composition", json.ToJsonString());
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(invalidState), invalidState, "Unsupported composition state.");
            }
        }

        var state = await CaptureRawState(id);
        await AssertInvalidSavedStateSurfaces(owner, other, id, replay, 1, "persisted composition detail", state);
    }

    [TestMethod]
    [DataRow("binding-pack-empty")]
    [DataRow("binding-pack-whitespace")]
    [DataRow("binding-pack-nontext")]
    [DataRow("binding-version-empty")]
    [DataRow("binding-version-invalid")]
    [DataRow("binding-version-nontext")]
    [DataRow("binding-element-empty")]
    [DataRow("binding-element-whitespace")]
    [DataRow("binding-element-nontext")]
    [DataRow("root-name-whitespace")]
    [DataRow("root-name-over-limit")]
    [DataRow("root-name-nontext")]
    [DataRow("root-ruleset-empty")]
    [DataRow("root-ruleset-nontext")]
    public async Task InvalidPersistedBindingOrRoot_IsSafeOwnerConflictWithoutMutation(string invalidState)
    {
        using var owner = await SignIn(_factory, "owner");
        using var other = await SignIn(_factory, "other");
        var id = await CreateFixture(owner);
        var initial = await Build(owner, id);
        var replay = new SaveCharacterDetailsRequest(initial.Revision, Guid.NewGuid(),
            "persisted root detail", null, null, null);
        await Action(owner, id, "details", replay);

        (string table, string column, object value) = invalidState switch
        {
            "binding-pack-empty" => ("character_build", "pack_id", string.Empty),
            "binding-pack-whitespace" => ("character_build", "pack_id", "  "),
            "binding-pack-nontext" => ("character_build", "pack_id", (object)new byte[] { 0x37 }),
            "binding-version-empty" => ("character_build", "pack_version", string.Empty),
            "binding-version-invalid" => ("character_build", "pack_version", "1.2"),
            "binding-version-nontext" => ("character_build", "pack_version", (object)new byte[] { 0x37 }),
            "binding-element-empty" => ("character_build", "character_element_id", string.Empty),
            "binding-element-whitespace" => ("character_build", "character_element_id", "  "),
            "binding-element-nontext" => ("character_build", "character_element_id", (object)new byte[] { 0x37 }),
            "root-name-whitespace" => ("character", "name", "  "),
            "root-name-over-limit" => ("character", "name", new string('x', 101)),
            "root-name-nontext" => ("character", "name", (object)new byte[] { 0x37 }),
            "root-ruleset-empty" => ("character", "ruleset_id", string.Empty),
            "root-ruleset-nontext" => ("character", "ruleset_id", (object)new byte[] { 0x37 }),
            _ => throw new ArgumentOutOfRangeException(nameof(invalidState), invalidState, "Unsupported persisted state.")
        };
        await CorruptColumn(id, table, column, value);

        var state = await CaptureRawState(id);
        await AssertInvalidSavedStateSurfaces(owner, other, id, replay, 1, "persisted root detail", state);
    }

    [TestMethod]
    public void PersistedValueValidators_ClassifyNullEmptyAndWrongStorageTypesExplicitly()
    {
        foreach (var value in new object?[] { null, string.Empty, "  ", 17L, new byte[] { 0x01 } })
        {
            var invalidText = () => CharacterReconstitution.ReadRequiredText(value, "content binding field");
            invalidText.Should().Throw<InvalidCharacterStateException>();

            var invalidName = () => CharacterReconstitution.ReadNameValue(value);
            invalidName.Should().Throw<InvalidCharacterStateException>();
        }

        CharacterReconstitution.ReadRulesetIdValue(null).Should().BeNull();
        var invalidRuleset = () => CharacterReconstitution.ReadRulesetIdValue(string.Empty);
        invalidRuleset.Should().Throw<InvalidCharacterStateException>();
        var invalidComposition = () => CharacterReconstitution.ReadCompositionJson(null);
        invalidComposition.Should().Throw<InvalidCharacterStateException>();
    }

    [TestMethod]
    public async Task LegacyNullNavigation_ProjectsInitialStageWithoutWritingUntilAcceptedEdit()
    {
        using var owner = await SignIn(_factory, "owner");
        var id = await CreateFixture(owner);
        var database = _factory.Services.GetRequiredService<IDbContextFactory<CharactersContext>>();
        await using (var context = await database.CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            record.NavigationJson = null;
            await context.SaveChangesAsync(testContext.CancellationToken);
        }

        var beforeRead = await StoredState(id);
        var projected = await Build(owner, id);
        projected.Navigation.Should().Be(new CharacterNavigationResponse("concept", "available",
            new CharacterDetailsResponse(null, null, null, null)));
        (await StoredState(id)).Should().Be(beforeRead);

        var accepted = await Action(owner, id, "navigation",
            new SaveCharacterNavigationRequest(projected.Revision, Guid.NewGuid(), "review"));
        accepted.Navigation.LastStageId.Should().Be("review");
        var migrated = await StoredState(id);
        migrated.NavigationJson.Should().Contain("\"version\":1").And.Contain("\"lastStageId\":\"review\"");
        migrated.Revision.Should().Be(beforeRead.Revision + 1);
        migrated.OperationCount.Should().Be(beforeRead.OperationCount + 1);
    }

    [TestMethod]
    public async Task WellFormedUnknownLegacyStage_IsRetainedAndReportedUnavailable()
    {
        using var owner = await SignIn(_factory, "owner");
        var id = await CreateFixture(owner);
        const string navigation = """{"version":1,"lastStageId":"retired-stage","details":{"concept":null,"appearance":null,"personality":null,"backstory":null}}""";
        var database = _factory.Services.GetRequiredService<IDbContextFactory<CharactersContext>>();
        await using (var context = await database.CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            record.NavigationJson = navigation;
            await context.SaveChangesAsync(testContext.CancellationToken);
        }

        var beforeRead = await StoredState(id);
        var projected = await Build(owner, id);
        projected.Navigation.LastStageId.Should().Be("retired-stage");
        projected.Navigation.LastStageStatus.Should().Be("unavailable");
        (await StoredState(id)).Should().Be(beforeRead);
    }

    [TestMethod]
    public async Task ExcessivePersistedDetail_IsRejectedWithoutRepair()
    {
        using var owner = await SignIn(_factory, "owner");
        var id = await CreateFixture(owner);
        var excessive = new string('x', 4001);
        var json = JsonSerializer.Serialize(new
        {
            version = 1,
            lastStageId = "origin",
            details = new { concept = excessive, appearance = (string?)null, personality = (string?)null, backstory = (string?)null }
        });
        var database = _factory.Services.GetRequiredService<IDbContextFactory<CharactersContext>>();
        await using (var context = await database.CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            record.NavigationJson = json;
            await context.SaveChangesAsync(testContext.CancellationToken);
        }

        var beforeRead = await StoredState(id);
        using var response = await owner.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        await AssertConflict(response, "character.saved-state-invalid",
            "urn:starlights:character:saved-state-invalid", excessive);
        (await StoredState(id)).Should().Be(beforeRead);
    }

    [TestMethod]
    [DataRow("missing")]
    [DataRow("null")]
    [DataRow("duplicate")]
    [DataRow("unknown")]
    [DataRow("unknown-override")]
    [DataRow("null-source-element")]
    [DataRow("null-choice-map")]
    [DataRow("wrong-choice-map")]
    [DataRow("null-receipt-list")]
    [DataRow("null-receipt")]
    [DataRow("null-owned-item")]
    [DataRow("unknown-owned-item")]
    [DataRow("null-option-overrides")]
    [DataRow("wrong-option-overrides")]
    [DataRow("null-ability-generation")]
    [DataRow("null-ability-method")]
    [DataRow("invalid-ability-method")]
    [DataRow("null-ability-rolls")]
    [DataRow("invalid-ability-roll-count")]
    [DataRow("null-ability-roll")]
    [DataRow("null-ability-dice")]
    [DataRow("invalid-ability-dice-count")]
    [DataRow("invalid-ability-die")]
    [DataRow("unsupported-stage")]
    public async Task InvalidPinnedComposition_BlocksOwnerReadsReceiptReplayAndEditsWithoutMutation(string invalidState)
    {
        using var owner = await SignIn(_factory, "owner");
        var id = await CreateFixture(owner);
        var initial = await Build(owner, id);
        var acceptedRequest = new SaveCharacterDetailsRequest(initial.Revision, Guid.NewGuid(),
            "persisted private detail", null, null, null);
        var accepted = await Action(owner, id, "details", acceptedRequest);
        await SetSourceState(id, invalidState);
        var corrupted = await CaptureRawState(id);

        using var detailsRead = await owner.GetAsync($"/api/characters/{id}", testContext.CancellationToken);
        await AssertConflict(detailsRead, "character.saved-state-invalid",
            "urn:starlights:character:saved-state-invalid", "persisted private detail");
        (await CaptureRawState(id)).Should().Be(corrupted);
        using var read = await owner.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        await AssertConflict(read, "character.saved-state-invalid",
            "urn:starlights:character:saved-state-invalid", "persisted private detail");
        (await CaptureRawState(id)).Should().Be(corrupted);

        using var replay = await Write(owner, $"/api/characters/{id}/details", acceptedRequest);
        await AssertConflict(replay, "character.saved-state-invalid",
            "urn:starlights:character:saved-state-invalid", "persisted private detail");
        (await CaptureRawState(id)).Should().Be(corrupted);
        using var navigation = await Write(owner, $"/api/characters/{id}/navigation",
            new SaveCharacterNavigationRequest(accepted.Revision, Guid.NewGuid(), "origin"));
        await AssertConflict(navigation, "character.saved-state-invalid",
            "urn:starlights:character:saved-state-invalid", "persisted private detail");
        (await CaptureRawState(id)).Should().Be(corrupted);
        using var details = await Write(owner, $"/api/characters/{id}/details",
            new SaveCharacterDetailsRequest(accepted.Revision, Guid.NewGuid(), "replacement", null, null, null));
        await AssertConflict(details, "character.saved-state-invalid",
            "urn:starlights:character:saved-state-invalid", "persisted private detail");
        (await CaptureRawState(id)).Should().Be(corrupted);

        using var other = await SignIn(_factory, "other");
        using var hiddenDetails = await other.GetAsync($"/api/characters/{id}", testContext.CancellationToken);
        hiddenDetails.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var hidden = await other.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var hiddenEdit = await Write(other, $"/api/characters/{id}/details",
            new SaveCharacterDetailsRequest(accepted.Revision, Guid.NewGuid(), "not-visible", null, null, null));
        hiddenEdit.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var hiddenNavigation = await Write(other, $"/api/characters/{id}/navigation",
            new SaveCharacterNavigationRequest(accepted.Revision, Guid.NewGuid(), "origin"));
        hiddenNavigation.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CaptureRawState(id)).Should().Be(corrupted);
    }

    [TestMethod]
    [DataRow("missing-option-overrides")]
    [DataRow("empty-option-overrides")]
    public async Task LegacyOptionOverridesDefaults_AreReadableAndOnlyWrittenOnAnEdit(string state)
    {
        using var owner = await SignIn(_factory, "owner");
        var id = await CreateFixture(owner);
        var initial = await Build(owner, id);
        var savedRequest = new SaveCharacterDetailsRequest(initial.Revision, Guid.NewGuid(),
            "legacy override default replay", null, null, null);
        var saved = await Action(owner, id, "details", savedRequest);
        await SetSourceState(id, state);
        var beforeRead = await CaptureRawState(id);

        using var details = await owner.GetAsync($"/api/characters/{id}", testContext.CancellationToken);
        details.StatusCode.Should().Be(HttpStatusCode.OK);
        using var build = await owner.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        build.StatusCode.Should().Be(HttpStatusCode.OK);
        (await CaptureRawState(id)).Should().Be(beforeRead);

        var replay = await Action(owner, id, "details", savedRequest);
        replay.Revision.Should().Be(saved.Revision);
        (await CaptureRawState(id)).Should().Be(beforeRead);

        var navigation = await Action(owner, id, "navigation",
            new SaveCharacterNavigationRequest(saved.Revision, Guid.NewGuid(), "origin"));
        navigation.Revision.Should().Be(saved.Revision + 1);

        var edited = await Action(owner, id, "details", new SaveCharacterDetailsRequest(
            navigation.Revision, Guid.NewGuid(), "valid legacy override default", null, null, null));
        edited.Revision.Should().Be(navigation.Revision + 1);
    }

    [TestMethod]
    public async Task UnexpectedEvaluatorFailure_RemainsServerErrorAndDoesNotAcceptAnEdit()
    {
        await _factory.DisposeAsync();
        _factory = new(_directory, f04Fixture: true, deepEvaluationFixture: true);
        await _factory.InitializeAsync(testContext.CancellationToken);
        using var owner = await SignIn(_factory, "owner");
        using var other = await SignIn(_factory, "other");
        var id = await CreateFixture(owner);
        var initial = await Build(owner, id);
        var acceptedRequest = new SaveCharacterDetailsRequest(initial.Revision, Guid.NewGuid(),
            "persisted evaluator detail", null, null, null);
        await Action(owner, id, "details", acceptedRequest);
        await CorruptColumn(id, "character_build", "pack_id", "fixture-f04-deep-evaluation");
        var before = await CaptureRawState(id);

        using var details = await owner.GetAsync($"/api/characters/{id}", testContext.CancellationToken);
        await AssertServerError(details, "persisted evaluator detail");
        (await CaptureRawState(id)).Should().Be(before);
        using var build = await owner.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        await AssertServerError(build, "persisted evaluator detail");
        (await CaptureRawState(id)).Should().Be(before);
        using var edit = await Write(owner, $"/api/characters/{id}/details",
            new SaveCharacterDetailsRequest(1, Guid.NewGuid(), "not accepted", null, null, null));
        await AssertServerError(edit, "persisted evaluator detail");
        (await CaptureRawState(id)).Should().Be(before);
        using var replay = await Write(owner, $"/api/characters/{id}/details", acceptedRequest);
        await AssertServerError(replay, "persisted evaluator detail");
        (await CaptureRawState(id)).Should().Be(before);
        using var hiddenDetails = await other.GetAsync($"/api/characters/{id}", testContext.CancellationToken);
        hiddenDetails.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var hiddenBuild = await other.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        hiddenBuild.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var hiddenEdit = await Write(other, $"/api/characters/{id}/details",
            new SaveCharacterDetailsRequest(1, Guid.NewGuid(), "hidden", null, null, null));
        hiddenEdit.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CaptureRawState(id)).Should().Be(before);
    }

    [TestMethod]
    [DataRow("argument")]
    [DataRow("invalid-operation")]
    [DataRow("decoder-argument")]
    [DataRow("decoder-invalid-operation")]
    [DataRow("decoder-null")]
    [DataRow("decoder-incompatible")]
    public async Task UnexpectedRulesetReconstitutionFailure_RemainsGenericServerErrorWithoutWrites(string failure)
    {
        await _factory.DisposeAsync();
        _factory = new(_directory, f04Fixture: true, reconstitutionFailure: true);
        await _factory.InitializeAsync(testContext.CancellationToken);
        using var owner = await SignIn(_factory, "owner");
        using var other = await SignIn(_factory, "other");
        var id = await CreateFixture(owner);
        var initial = await Build(owner, id);
        var acceptedRequest = new SaveCharacterDetailsRequest(initial.Revision, Guid.NewGuid(),
            "persisted validator detail", null, null, null);
        await Action(owner, id, "details", acceptedRequest);
        var before = await CaptureRawState(id);
        var failingRuleset = _factory.Services.GetRequiredService<FailureInjectingCharacterRuleset>();
        switch (failure)
        {
            case "argument":
                failingRuleset.ThrowArgumentException();
                break;
            case "invalid-operation":
                failingRuleset.ThrowInvalidOperationException();
                break;
            case "decoder-argument":
                failingRuleset.ThrowDecoderArgumentException();
                break;
            case "decoder-invalid-operation":
                failingRuleset.ThrowDecoderInvalidOperationException();
                break;
            case "decoder-null":
                failingRuleset.ReturnNullFromDecoder();
                break;
            case "decoder-incompatible":
                failingRuleset.ReturnIncompatibleCompositionFromDecoder();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(failure), failure, "Unsupported injected failure.");
        }

        var decoderCountBeforeOwnerRequests = failingRuleset.PersistedDecodeCount;
        using var details = await owner.GetAsync($"/api/characters/{id}", testContext.CancellationToken);
        await AssertServerError(details, "persisted validator detail");
        (await CaptureRawState(id)).Should().Be(before);
        using var build = await owner.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        await AssertServerError(build, "persisted validator detail");
        (await CaptureRawState(id)).Should().Be(before);
        using var edit = await Write(owner, $"/api/characters/{id}/details",
            new SaveCharacterDetailsRequest(1, Guid.NewGuid(), "not accepted", null, null, null));
        await AssertServerError(edit, "persisted validator detail");
        (await CaptureRawState(id)).Should().Be(before);
        using var replay = await Write(owner, $"/api/characters/{id}/details", acceptedRequest);
        await AssertServerError(replay, "persisted validator detail");
        (await CaptureRawState(id)).Should().Be(before);
        var decoderCountAfterOwnerRequests = failingRuleset.PersistedDecodeCount;
        decoderCountAfterOwnerRequests.Should().BeGreaterThan(decoderCountBeforeOwnerRequests);
        using var hiddenDetails = await other.GetAsync($"/api/characters/{id}", testContext.CancellationToken);
        hiddenDetails.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var hiddenBuild = await other.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        hiddenBuild.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var hiddenEdit = await Write(other, $"/api/characters/{id}/details",
            new SaveCharacterDetailsRequest(1, Guid.NewGuid(), "hidden", null, null, null));
        hiddenEdit.StatusCode.Should().Be(HttpStatusCode.NotFound);
        failingRuleset.PersistedDecodeCount.Should().Be(decoderCountAfterOwnerRequests);
        (await CaptureRawState(id)).Should().Be(before);
    }

    [TestMethod]
    public async Task ApplicationRolls_RoundTripCurrentAndLegacyBytesAcrossReadsEditsReplayAndRestart()
    {
        using var owner = await SignIn(_factory, "owner");
        using var other = await SignIn(_factory, "other");
        var id = await CreateFixture(owner);
        var initial = await Build(owner, id);
        var generate = new ChangeCharacterAbilityGenerationRequest(
            initial.Revision, Guid.NewGuid(), "application-rolls", ConfirmReplacement: true);

        var generated = await Action(owner, id, "ability-generation", generate);
        generated.Revision.Should().Be(initial.Revision + 1);
        generated.AcceptedRevision.Should().Be(generated.Revision);
        generated.AbilityGeneration.Method.Should().Be("application-rolls");
        generated.AbilityGeneration.Rolls.Should().HaveCount(6);
        foreach (var roll in generated.AbilityGeneration.Rolls)
        {
            roll.Dice.Should().HaveCount(4);
            roll.Total.Should().Be(roll.Dice.Sum() - roll.Dice.Min());
        }

        var current = await StoredState(id);
        AssertPersistedRolls(current.Composition, generated.AbilityGeneration, includeTotal: true);
        using (var details = await owner.GetAsync($"/api/characters/{id}", testContext.CancellationToken))
        {
            details.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var currentRead = await Build(owner, id);
        AssertRollsEqual(currentRead.AbilityGeneration, generated.AbilityGeneration);
        var currentState = await CaptureRawState(id);
        using (var hiddenDetails = await other.GetAsync($"/api/characters/{id}", testContext.CancellationToken))
        {
            hiddenDetails.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        using (var hiddenBuild = await other.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken))
        {
            hiddenBuild.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        (await CaptureRawState(id)).Should().Be(currentState);

        var matchingReplay = await Action(owner, id, "ability-generation", generate);
        matchingReplay.Revision.Should().Be(generated.Revision);
        matchingReplay.AcceptedRevision.Should().Be(generated.Revision);
        AssertRollsEqual(matchingReplay.AbilityGeneration, generated.AbilityGeneration);
        (await CaptureRawState(id)).Should().Be(currentState);

        var pointBuy = await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(
                matchingReplay.Revision, Guid.NewGuid(), "point-buy", ConfirmReplacement: true));
        pointBuy.AbilityGeneration.Method.Should().Be("point-buy");
        AssertRollsEqual(pointBuy.AbilityGeneration, generated.AbilityGeneration);

        var switchedBack = await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(
                pointBuy.Revision, Guid.NewGuid(), "application-rolls", ConfirmReplacement: true));
        switchedBack.AbilityGeneration.Method.Should().Be("application-rolls");
        AssertRollsEqual(switchedBack.AbilityGeneration, generated.AbilityGeneration);
        var beforeCurrentRestart = await CaptureRawState(id);

        await Restart(withFixture: true);
        using var reopened = await SignIn(_factory, "owner");
        using var reopenedOther = await SignIn(_factory, "other");
        using (var details = await reopened.GetAsync($"/api/characters/{id}", testContext.CancellationToken))
        {
            details.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var afterCurrentRestart = await Build(reopened, id);
        AssertRollsEqual(afterCurrentRestart.AbilityGeneration, generated.AbilityGeneration);
        afterCurrentRestart.Revision.Should().Be(switchedBack.Revision);
        using (var hidden = await reopenedOther.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken))
        {
            hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        (await CaptureRawState(id)).Should().Be(beforeCurrentRestart);

        var legacyRecord = await StoredState(id);
        var legacyGeneration = new AbilityGeneration(generated.AbilityGeneration.Method,
            generated.AbilityGeneration.Rolls.Select(roll => new AbilityRoll(roll.Dice)).ToArray());
        var historicComposition = ReplacePersistedAbilityGeneration(
            legacyRecord.Composition, JsonSerializer.Serialize(legacyGeneration));
        await CorruptColumn(id, "character_build", "composition", historicComposition);
        var historicBytes = await StoredState(id);
        AssertPersistedRolls(historicBytes.Composition, generated.AbilityGeneration, includeTotal: true);
        var beforeHistoricReads = await CaptureRawState(id);

        using (var historicDetails = await reopened.GetAsync($"/api/characters/{id}", testContext.CancellationToken))
        {
            historicDetails.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var historicRead = await Build(reopened, id);
        AssertRollsEqual(historicRead.AbilityGeneration, generated.AbilityGeneration);
        (await CaptureRawState(id)).Should().Be(beforeHistoricReads);

        var historicReplay = await Action(reopened, id, "ability-generation", generate);
        historicReplay.Revision.Should().Be(switchedBack.Revision);
        historicReplay.AcceptedRevision.Should().Be(generated.Revision);
        AssertRollsEqual(historicReplay.AbilityGeneration, generated.AbilityGeneration);
        (await CaptureRawState(id)).Should().Be(beforeHistoricReads);
        using (var historicHidden = await reopenedOther.GetAsync($"/api/characters/{id}", testContext.CancellationToken))
        {
            historicHidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        (await CaptureRawState(id)).Should().Be(beforeHistoricReads);

        await Restart(withFixture: true);
        using var finalOwner = await SignIn(_factory, "owner");
        using var finalOther = await SignIn(_factory, "other");
        var beforeLegacyRestart = await CaptureRawState(id);
        using (var finalDetails = await finalOwner.GetAsync($"/api/characters/{id}", testContext.CancellationToken))
        {
            finalDetails.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var afterLegacyRestart = await Build(finalOwner, id);
        AssertRollsEqual(afterLegacyRestart.AbilityGeneration, generated.AbilityGeneration);
        afterLegacyRestart.Revision.Should().Be(switchedBack.Revision);
        (await CaptureRawState(id)).Should().Be(beforeLegacyRestart);

        var legacyReplayAfterRestart = await Action(finalOwner, id, "ability-generation", generate);
        legacyReplayAfterRestart.Revision.Should().Be(switchedBack.Revision);
        legacyReplayAfterRestart.AcceptedRevision.Should().Be(generated.Revision);
        AssertRollsEqual(legacyReplayAfterRestart.AbilityGeneration, generated.AbilityGeneration);
        (await CaptureRawState(id)).Should().Be(beforeLegacyRestart);
        using (var hiddenDetails = await finalOther.GetAsync($"/api/characters/{id}", testContext.CancellationToken))
        {
            hiddenDetails.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        using (var hidden = await finalOther.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken))
        {
            hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        (await CaptureRawState(id)).Should().Be(beforeLegacyRestart);
    }

    [TestMethod]
    [DataRow("duplicate-total")]
    [DataRow("wrong-type-total")]
    [DataRow("inconsistent-total")]
    public async Task MalformedPersistedApplicationRollTotals_AreSafeOwnerConflictsWithoutMutation(string invalidTotal)
    {
        using var owner = await SignIn(_factory, "owner");
        using var other = await SignIn(_factory, "other");
        var id = await CreateFixture(owner);
        var initial = await Build(owner, id);
        var generate = new ChangeCharacterAbilityGenerationRequest(
            initial.Revision, Guid.NewGuid(), "application-rolls", ConfirmReplacement: true);
        var accepted = await Action(owner, id, "ability-generation", generate);
        accepted.AcceptedRevision.Should().Be(accepted.Revision);
        accepted.AbilityGeneration.Rolls.Should().HaveCount(6);

        var persisted = await StoredState(id);
        var corruptedComposition = ReplacePersistedAbilityGeneration(
            persisted.Composition, MalformedApplicationGenerationJson(invalidTotal));
        await CorruptColumn(id, "character_build", "composition", corruptedComposition);
        var corrupted = await CaptureRawState(id);

        using (var details = await owner.GetAsync($"/api/characters/{id}", testContext.CancellationToken))
        {
            await AssertConflict(details, "character.saved-state-invalid",
                "urn:starlights:character:saved-state-invalid", "persisted roll total");
        }

        (await CaptureRawState(id)).Should().Be(corrupted);
        using (var build = await owner.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken))
        {
            await AssertConflict(build, "character.saved-state-invalid",
                "urn:starlights:character:saved-state-invalid", "persisted roll total");
        }

        (await CaptureRawState(id)).Should().Be(corrupted);
        using (var hiddenDetails = await other.GetAsync($"/api/characters/{id}", testContext.CancellationToken))
        {
            hiddenDetails.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        using (var hiddenBuild = await other.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken))
        {
            hiddenBuild.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        (await CaptureRawState(id)).Should().Be(corrupted);
    }

    [TestMethod]
    [DataRow("missing")]
    [DataRow("null")]
    public async Task ExactLegacyBinding_SourceFallbackIsReadOnlyAndSurvivesRestart(string sourceState)
    {
        using var owner = await SignIn(_factory, "owner");
        var id = await Create(owner, new()
        {
            Name = "Legacy reference",
            RulesetId = "DND5E5",
            PackId = "srd-5.2.1",
            PackVersion = "0.2.0",
            CharacterElementId = "srd521:character:default"
        });
        await SetSourceState(id, sourceState);
        var beforeRead = await StoredState(id);

        var projected = await Build(owner, id);
        projected.Content.Should().Be(new CharacterBuildContentResponse(
            "srd-5.2.1", "0.2.0", "srd521:character:default"));
        projected.Sources.Should().ContainSingle(source => source.Id == "source:srd-5.2.1" && source.Selected);
        (await StoredState(id)).Should().Be(beforeRead);

        await Restart(withFixture: true);
        using var reopened = await SignIn(_factory, "owner");
        var afterRestart = await Build(reopened, id);
        afterRestart.Content.PackVersion.Should().Be("0.2.0");
        afterRestart.Sources.Should().ContainSingle(source => source.Id == "source:srd-5.2.1" && source.Selected);
        (await StoredState(id)).Should().Be(beforeRead);
    }

    [TestMethod]
    public async Task FactsNullInitializationOnlyState_ReconstitutesWithoutWritingOrSubstitution()
    {
        await _factory.DisposeAsync();
        _factory = new(_directory);
        await _factory.InitializeAsync(testContext.CancellationToken);
        var ownerId = Guid.NewGuid();
        var ruleset = new Starlights.RuleSets.DND5E5.Rules.Ruleset();
        var binding = new CharacterContentBinding(
            "srd-5.2.1", "0.1.0", "srd521:character:default");
        var character = Character.Create(ownerId, "Initialization only",
            new CharacterBuild(ruleset, binding, ruleset.Initialize(binding)));
        ((CharacterComposition)character.Build!.Composition).Facts.Should().BeNull();
        var store = _factory.Services.GetRequiredService<ICharacterBuildStore>();
        var accessor = _factory.Services.GetRequiredService<IHttpContextAccessor>();
        var previousContext = accessor.HttpContext;
        accessor.HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, ownerId.ToString())], "test"))
        };
        try
        {
            await store.CreateAsync(character, testContext.CancellationToken);
        }
        finally
        {
            accessor.HttpContext = previousContext;
        }

        var id = character.Id.Value;
        var before = await CaptureRawState(id);

        var restored = await store.GetAsync(id, ownerId, testContext.CancellationToken);

        restored.Should().NotBeNull();
        ((CharacterComposition)restored!.Build!.Composition).Facts.Should().BeNull();
        restored.Build.Content.Should().Be(binding);
        (await CaptureRawState(id)).Should().Be(before);

        await Restart(withFixture: true);
        var reopenedStore = _factory.Services.GetRequiredService<ICharacterBuildStore>();
        var reopened = await reopenedStore.GetAsync(id, ownerId, testContext.CancellationToken);

        reopened.Should().NotBeNull();
        ((CharacterComposition)reopened!.Build!.Composition).Facts.Should().BeNull();
        (await CaptureRawState(id)).Should().Be(before);
    }

    [TestMethod]
    public async Task ExplicitEmptySourceRestriction_RemainsEmptyAcrossRestart()
    {
        using var owner = await SignIn(_factory, "owner");
        var id = await CreateFixture(owner);
        var initial = await Build(owner, id);
        var empty = await Action(owner, id, "sources",
            new SetCharacterSourcesRequest(initial.Revision, Guid.NewGuid(), []));

        empty.Sources.Should().NotBeEmpty().And.OnlyContain(source => !source.Selected);
        empty.Selections.Single(selection => selection.Id.EndsWith("/browse", StringComparison.Ordinal))
            .Options.Should().BeEmpty();
        using (var json = JsonDocument.Parse((await StoredState(id)).Composition))
        {
            json.RootElement.GetProperty("Facts").GetProperty("SourceIds").ValueKind
                .Should().Be(JsonValueKind.Array);
            json.RootElement.GetProperty("Facts").GetProperty("SourceIds").GetArrayLength().Should().Be(0);
        }

        var beforeRestart = await StoredState(id);
        await Restart(withFixture: true);
        using var reopened = await SignIn(_factory, "owner");
        var restored = await Build(reopened, id);
        restored.Sources.Should().NotBeEmpty().And.OnlyContain(source => !source.Selected);
        restored.Selections.Single(selection => selection.Id.EndsWith("/browse", StringComparison.Ordinal))
            .Options.Should().BeEmpty();
        (await StoredState(id)).Should().Be(beforeRestart);
    }

    [TestMethod]
    public async Task OpenApi_DeclaresConcreteFourWayProblemSchemaForBuildReadsAndEdits()
    {
        using var client = _factory.Browser();
        using var response = await client.GetAsync("/openapi/v1.json", testContext.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        var root = document.RootElement;
        var affected = new (string Path, string Method)[]
        {
            ("/api/characters/{characterId}/build", "get"),
            ("/api/characters/{characterId}", "get"),
            ("/api/characters/{characterId}/choices", "post"),
            ("/api/characters/{characterId}/navigation", "post"),
            ("/api/characters/{characterId}/details", "post"),
            ("/api/characters/{characterId}/sources", "post"),
            ("/api/characters/{characterId}/character-options", "post"),
            ("/api/characters/{characterId}/ability-scores", "post"),
            ("/api/characters/{characterId}/ability-generation", "post"),
            ("/api/characters/{characterId}/equipment-claims", "post"),
            ("/api/characters/{characterId}/equipment", "post"),
            ("/api/characters/{characterId}/name", "post")
        };

        foreach (var (path, method) in affected)
        {
            var response409 = root.GetProperty("paths").GetProperty(path).GetProperty(method)
                .GetProperty("responses").GetProperty("409");
            response409.GetProperty("content").GetProperty("application/problem+json").GetProperty("schema")
                .GetProperty("$ref").GetString().Should().Be("#/components/schemas/CharacterConflictProblem");
        }

        var problemSchema = root.GetProperty("components").GetProperty("schemas").GetProperty("CharacterConflictProblem");
        problemSchema.GetProperty("required").EnumerateArray().Select(value => value.GetString())
            .Should().BeEquivalentTo(["type", "title", "status", "detail", "code"]);
        problemSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name)
            .Should().BeEquivalentTo(["type", "title", "status", "detail", "code", "traceId"]);
        var properties = problemSchema.GetProperty("properties");
        var status = properties.GetProperty("status");
        status.GetProperty("type").GetString().Should().Be("integer");
        status.GetProperty("format").GetString().Should().Be("int32");
        status.TryGetProperty("anyOf", out _).Should().BeFalse();
        status.TryGetProperty("oneOf", out _).Should().BeFalse();
        var traceId = properties.GetProperty("traceId");
        traceId.GetProperty("type").GetRawText().Should().Be("\"string\"", $"Schema: {traceId.GetRawText()}");
        traceId.TryGetProperty("anyOf", out _).Should().BeFalse();
        traceId.TryGetProperty("oneOf", out _).Should().BeFalse();
        problemSchema.GetProperty("required").EnumerateArray().Select(value => value.GetString())
            .Should().NotContain("traceId");

        var schemas = root.GetProperty("components").GetProperty("schemas");
        var buildSchema = schemas.GetProperty(nameof(CharacterBuildResponse));
        var buildRequired = buildSchema.GetProperty("required").EnumerateArray()
            .Select(value => value.GetString()).ToArray();
        buildRequired.Should().Contain([
            "content", "navigation", "stages", "sources", "characterOptionGroups",
            "retainedAnswers", "completionIssues", "readinessIssues"
        ]);
        buildSchema.GetProperty("properties").GetProperty("status").GetProperty("type").GetString()
            .Should().Be("string");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterBuildStageResponse)),
            "state", "reasons", "sections");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterBuildSectionResponse)),
            "decisionIds", "abilityIds", "offerIds");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterBuildContentResponse)),
            "packId", "packVersion", "characterElementId");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterNavigationResponse)),
            "lastStageId", "lastStageStatus", "details");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterDetailsResponse)),
            "concept", "appearance", "personality", "backstory");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterSourceResponse)),
            "id", "name", "selected");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterOptionGroupResponse)),
            "id", "name", "offers");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterOptionOfferResponse)),
            "id", "targetElementId", "name", "description", "sourceId", "offerDefault", "elementDefault",
            "override", "effectiveEnabled", "defaultSource", "originId", "decisions", "mechanics");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterDecisionSummaryResponse)),
            "id", "name", "count");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterMechanicSummaryResponse)),
            "id", "kind", "summary");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterSelectionResponse)),
            "originId", "stageId", "required", "recordedCount", "remainingCount", "excessCount",
            "options", "recordedAnswers");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterOptionResponse)),
            "sourceId", "eligibility", "decisions", "mechanics");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterEligibilityResponse)), "state", "reasons");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterReasonResponse)), "subject", "dependencies");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterReasonSubjectResponse)),
            "kind", "id", "originId");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterRecordedAnswerResponse)), "state", "reasons");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterAbilityResponse)), "issues");
        AssertRequiredSchemaProperties(schemas.GetProperty(nameof(CharacterStatisticResponse)), "issues");
        AssertArrayProperty(buildSchema, "stages");
        AssertArrayProperty(buildSchema, "sources");
        AssertArrayProperty(buildSchema, "characterOptionGroups");
        AssertArrayProperty(buildSchema, "retainedAnswers");
        AssertArrayProperty(buildSchema, "completionIssues");
        AssertArrayProperty(buildSchema, "readinessIssues");
        AssertArrayProperty(schemas.GetProperty(nameof(CharacterBuildStageResponse)), "sections");
        AssertArrayProperty(schemas.GetProperty(nameof(CharacterBuildStageResponse)), "reasons");
        AssertArrayProperty(schemas.GetProperty(nameof(CharacterBuildSectionResponse)), "decisionIds");
        AssertArrayProperty(schemas.GetProperty(nameof(CharacterBuildSectionResponse)), "abilityIds");
        AssertArrayProperty(schemas.GetProperty(nameof(CharacterBuildSectionResponse)), "offerIds");
        AssertArrayProperty(schemas.GetProperty(nameof(CharacterOptionGroupResponse)), "offers");
        AssertArrayProperty(schemas.GetProperty(nameof(CharacterOptionOfferResponse)), "decisions");
        AssertArrayProperty(schemas.GetProperty(nameof(CharacterOptionOfferResponse)), "mechanics");
        AssertArrayProperty(schemas.GetProperty(nameof(CharacterSelectionResponse)), "options");
        AssertArrayProperty(schemas.GetProperty(nameof(CharacterSelectionResponse)), "recordedAnswers");
        AssertArrayProperty(schemas.GetProperty(nameof(CharacterEligibilityResponse)), "reasons");
        AssertArrayProperty(schemas.GetProperty(nameof(CharacterReasonResponse)), "dependencies");
        AssertArrayProperty(schemas.GetProperty(nameof(CharacterRecordedAnswerResponse)), "reasons");
        AssertArrayProperty(schemas.GetProperty(nameof(CharacterAbilityResponse)), "issues");
        AssertArrayProperty(schemas.GetProperty(nameof(CharacterStatisticResponse)), "issues");

        using var owner = await SignIn(_factory, "owner");
        var id = await CreateFixture(owner);
        var startingBuild = await Build(owner, id);
        await Action(owner, id, "ability-scores", new AssignCharacterAbilitiesRequest(
            startingBuild.Revision, Guid.NewGuid(), new() { ["a"] = 12 }));
        using (var buildResponse = await owner.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken))
        {
            buildResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            using var payload = JsonDocument.Parse(await buildResponse.Content.ReadAsStringAsync(testContext.CancellationToken));
            var buildJson = payload.RootElement;
            buildJson.GetProperty("status").ValueKind.Should().Be(JsonValueKind.String);
            buildJson.EnumerateObject().Select(property => property.Name).Should().Contain([
                "characterId", "name", "revision", "status", "selections", "content", "navigation",
                "stages", "sources", "characterOptionGroups", "retainedAnswers", "completionIssues", "readinessIssues"
            ]);
            buildJson.GetProperty("content").EnumerateObject().Select(property => property.Name)
                .Should().Contain(["packId", "packVersion", "characterElementId"]);
            buildJson.GetProperty("navigation").GetProperty("details").EnumerateObject()
                .Select(property => property.Name).Should().Contain(["concept", "appearance", "personality", "backstory"]);
            var selection = buildJson.GetProperty("selections").EnumerateArray()
                .First(item => item.GetProperty("options").GetArrayLength() > 0);
            selection.EnumerateObject().Select(property => property.Name).Should().Contain([
                "originId", "stageId", "required", "recordedCount", "remainingCount", "excessCount", "options", "recordedAnswers"
            ]);
            var option = selection.GetProperty("options")[0];
            option.EnumerateObject().Select(property => property.Name)
                .Should().Contain(["sourceId", "eligibility", "decisions", "mechanics"]);
            option.GetProperty("eligibility").GetProperty("reasons").ValueKind.Should().Be(JsonValueKind.Array);
            var stage = buildJson.GetProperty("stages")[0];
            stage.GetProperty("state").ValueKind.Should().Be(JsonValueKind.String);
            stage.GetProperty("reasons").ValueKind.Should().Be(JsonValueKind.Array);
            stage.GetProperty("sections").ValueKind.Should().Be(JsonValueKind.Array);
            var group = buildJson.GetProperty("characterOptionGroups").EnumerateArray()
                .First(item => item.GetProperty("offers").GetArrayLength() > 0);
            var offer = group.GetProperty("offers")[0];
            offer.EnumerateObject().Select(property => property.Name).Should().Contain([
                "targetElementId", "sourceId", "offerDefault", "elementDefault", "override",
                "effectiveEnabled", "defaultSource", "originId", "decisions", "mechanics"
            ]);
            offer.GetProperty("decisions").ValueKind.Should().Be(JsonValueKind.Array);
            offer.GetProperty("mechanics").ValueKind.Should().Be(JsonValueKind.Array);
            buildJson.GetProperty("sources").ValueKind.Should().Be(JsonValueKind.Array);
            buildJson.GetProperty("retainedAnswers").ValueKind.Should().Be(JsonValueKind.Array);
            buildJson.GetProperty("completionIssues").ValueKind.Should().Be(JsonValueKind.Array);
            buildJson.GetProperty("readinessIssues").ValueKind.Should().Be(JsonValueKind.Array);
            buildJson.GetProperty("abilities")[0].GetProperty("issues").ValueKind.Should().Be(JsonValueKind.Array);
            buildJson.GetProperty("sheet").GetProperty("statistics")[0].GetProperty("issues").ValueKind
                .Should().Be(JsonValueKind.Array);
        }

        using var conflict = await Write(owner, $"/api/characters/{id}/navigation",
            new SaveCharacterNavigationRequest(0, Guid.NewGuid(), "concept"));
        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
        conflict.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        using var body = JsonDocument.Parse(await conflict.Content.ReadAsStringAsync(testContext.CancellationToken));
        body.RootElement.GetProperty("status").ValueKind.Should().Be(JsonValueKind.Number);
        body.RootElement.GetProperty("status").GetInt32().Should().Be(409);
        body.RootElement.TryGetProperty("traceId", out _).Should().BeFalse();
        body.RootElement.EnumerateObject().Select(property => property.Name)
            .Should().BeEquivalentTo(["type", "title", "status", "detail", "code"]);

        var tracePayload = JsonSerializer.SerializeToElement(
            new CharacterConflictProblem("urn:test", "Conflict", 409, "Safe detail.", "test.conflict")
            {
                TraceId = "server-correlation-id"
            },
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        tracePayload.GetProperty("traceId").ValueKind.Should().Be(JsonValueKind.String);
        tracePayload.GetProperty("traceId").GetString().Should().Be("server-correlation-id");
    }

    [TestMethod]
    public async Task AddNavigationMigration_AddsNullableLegacySentinelWithoutChangingExistingRows()
    {
        var path = Path.Combine(_directory, "migration.db");
        var options = new DbContextOptionsBuilder<CharactersContext>()
            .UseSqlite($"Data Source={path};Pooling=False").Options;
        await using var context = new CharactersContext(options);
        await context.Database.OpenConnectionAsync(testContext.CancellationToken);
        var connection = context.Database.GetDbConnection();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                CREATE TABLE "character_build" ("character_id" TEXT NOT NULL PRIMARY KEY);
                CREATE TABLE "__EFMigrationsHistory" ("MigrationId" TEXT NOT NULL PRIMARY KEY, "ProductVersion" TEXT NOT NULL);
                INSERT INTO "character_build" ("character_id") VALUES ('legacy-row');
                """;
            await command.ExecuteNonQueryAsync(testContext.CancellationToken);
        }

        const string targetMigration = "20261128150000_AddCharacterNavigation";
        var migrations = context.Database.GetMigrations()
            .Where(id => string.CompareOrdinal(id, targetMigration) < 0).ToArray();
        foreach (var migration in migrations)
        {
            await using var history = connection.CreateCommand();
            history.CommandText = "INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES (@id, '11.0.0')";
            var parameter = history.CreateParameter();
            parameter.ParameterName = "@id";
            parameter.Value = migration;
            history.Parameters.Add(parameter);
            await history.ExecuteNonQueryAsync(testContext.CancellationToken);
        }

        await context.GetService<IMigrator>().MigrateAsync(targetMigration,
            testContext.CancellationToken);
        (await context.Database.GetAppliedMigrationsAsync(testContext.CancellationToken))
            .Should().BeEquivalentTo(migrations.Append(targetMigration));
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT \"navigation_json\" FROM \"character_build\" WHERE \"character_id\" = 'legacy-row'";
            (await command.ExecuteScalarAsync(testContext.CancellationToken)).Should().Be(DBNull.Value);
        }
    }

    private async Task<Guid> CreateFixture(HttpClient owner)
        => await Create(owner, new()
        {
            Name = "Synthetic",
            RulesetId = "DND5E5",
            PackId = FixturePackId,
            PackVersion = FixtureVersion,
            CharacterElementId = CharacterElementId
        });

    private async Task<Guid> Create(HttpClient browser, CreateCharacterRequest request)
    {
        using var response = await Write(browser, "/api/characters", request);
        response.StatusCode.Should().Be(HttpStatusCode.Created,
            await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
    }

    private async Task<CharacterBuildResponse> Build(HttpClient browser, Guid id)
    {
        using var response = await browser.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK,
            await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken))!;
    }

    private async Task<CharacterBuildResponse> Action(HttpClient browser, Guid id, string action, ICharacterEditRequest request)
    {
        using var response = await Write(browser, $"/api/characters/{id}/{action}", request);
        response.StatusCode.Should().Be(HttpStatusCode.OK,
            await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken))!;
    }

    private async Task<HttpClient> SignIn(CharacterApplicationFactory factory, string username)
    {
        var browser = factory.Browser();
        using var response = await Write(browser, "/api/identity/sign-in",
            new SignInRequest { Username = username, Password = Password });
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        return browser;
    }

    private async Task<HttpResponseMessage> Write(HttpClient browser, string path, object? body = null)
    {
        var token = await browser.GetFromJsonAsync<AntiforgeryResponse>("/api/identity/antiforgery",
            testContext.CancellationToken) ?? throw new InvalidOperationException("Missing antiforgery response.");
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add(token.HeaderName, token.RequestToken);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await browser.SendAsync(request, testContext.CancellationToken);
    }

    private async Task AssertConflict(HttpResponseMessage response, string code, string type, string privateText)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        var body = await response.Content.ReadFromJsonAsync<CharacterConflictProblem>(testContext.CancellationToken);
        body.Should().NotBeNull();
        body!.Code.Should().Be(code);
        body.Type.Should().Be(type);
        body.Status.Should().Be(409);
        var (title, detail) = code switch
        {
            "character.revision-conflict" => ("Character revision or operation conflict.",
                "Reload the current Character before reapplying this input. Reuse an operation identity only with its original input."),
            "character.content-unavailable" => ("Pinned Character content is unavailable.",
                "The exact pinned content is unavailable; no replacement was selected."),
            "character.build-unsupported" => ("Character build is unsupported.",
                "The pinned binding does not support this build operation."),
            "character.saved-state-invalid" => ("Saved Character state is invalid.",
                "The saved Character cannot be read safely; no changes were made."),
            _ => throw new InvalidOperationException($"Unexpected conflict discriminator: {code}")
        };
        body.Title.Should().Be(title);
        body.Detail.Should().Be(detail);
        body.Detail.Should().NotContain(privateText);
        var raw = await response.Content.ReadAsStringAsync(testContext.CancellationToken);
        raw.Should().NotContain(privateText).And.NotContain("extensions").And.NotContain("\"instance\"");
    }

    private async Task AssertServerError(HttpResponseMessage response, string privateText)
    {
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        var body = await response.Content.ReadAsStringAsync(testContext.CancellationToken);
        body.Should().NotContain(privateText).And.NotContain("Injected test")
            .And.NotContain("saved-state-invalid");
    }

    private async Task AssertInvalidSavedStateSurfaces(HttpClient owner, HttpClient other, Guid id,
        SaveCharacterDetailsRequest replay, long revision, string privateText, string before)
    {
        using (var details = await owner.GetAsync($"/api/characters/{id}", testContext.CancellationToken))
        {
            await AssertConflict(details, "character.saved-state-invalid",
                "urn:starlights:character:saved-state-invalid", privateText);
        }
        (await CaptureRawState(id)).Should().Be(before);

        using (var build = await owner.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken))
        {
            await AssertConflict(build, "character.saved-state-invalid",
                "urn:starlights:character:saved-state-invalid", privateText);
        }
        (await CaptureRawState(id)).Should().Be(before);

        using (var retry = await Write(owner, $"/api/characters/{id}/details", replay))
        {
            await AssertConflict(retry, "character.saved-state-invalid",
                "urn:starlights:character:saved-state-invalid", privateText);
        }
        (await CaptureRawState(id)).Should().Be(before);

        using (var navigation = await Write(owner, $"/api/characters/{id}/navigation",
            new SaveCharacterNavigationRequest(revision, Guid.NewGuid(), "origin")))
        {
            await AssertConflict(navigation, "character.saved-state-invalid",
                "urn:starlights:character:saved-state-invalid", privateText);
        }
        (await CaptureRawState(id)).Should().Be(before);

        using (var details = await Write(owner, $"/api/characters/{id}/details",
            new SaveCharacterDetailsRequest(revision, Guid.NewGuid(), "replacement", null, null, null)))
        {
            await AssertConflict(details, "character.saved-state-invalid",
                "urn:starlights:character:saved-state-invalid", privateText);
        }
        (await CaptureRawState(id)).Should().Be(before);

        using (var hiddenDetails = await other.GetAsync($"/api/characters/{id}", testContext.CancellationToken))
        {
            hiddenDetails.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        using (var hiddenBuild = await other.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken))
        {
            hiddenBuild.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        using (var hiddenEdit = await Write(other, $"/api/characters/{id}/details",
            new SaveCharacterDetailsRequest(revision, Guid.NewGuid(), "hidden", null, null, null)))
        {
            hiddenEdit.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        using (var hiddenNavigation = await Write(other, $"/api/characters/{id}/navigation",
            new SaveCharacterNavigationRequest(revision, Guid.NewGuid(), "origin")))
        {
            hiddenNavigation.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        (await CaptureRawState(id)).Should().Be(before);
    }

    private static void AssertRollsEqual(
        CharacterAbilityGenerationResponse actual,
        CharacterAbilityGenerationResponse expected)
    {
        actual.Rolls.Should().HaveCount(expected.Rolls.Count);
        for (var index = 0; index < expected.Rolls.Count; index++)
        {
            actual.Rolls[index].Dice.Should().Equal(expected.Rolls[index].Dice);
            actual.Rolls[index].Total.Should().Be(expected.Rolls[index].Total);
        }
    }

    private static void AssertPersistedRolls(
        string composition,
        CharacterAbilityGenerationResponse expected,
        bool includeTotal)
    {
        using var document = JsonDocument.Parse(composition);
        var generation = document.RootElement.GetProperty("Facts").GetProperty("AbilityGeneration");
        generation.GetProperty("Method").GetString().Should().Be(expected.Method);
        var rolls = generation.GetProperty("Rolls").EnumerateArray().ToArray();
        rolls.Should().HaveCount(expected.Rolls.Count);
        for (var index = 0; index < rolls.Length; index++)
        {
            rolls[index].GetProperty("Dice").EnumerateArray().Select(die => die.GetInt32())
                .Should().Equal(expected.Rolls[index].Dice);
            if (includeTotal)
            {
                rolls[index].GetProperty("Total").GetInt32().Should().Be(expected.Rolls[index].Total);
            }
            else
            {
                rolls[index].TryGetProperty("Total", out _).Should().BeFalse();
            }
        }
    }

    private static string ReplacePersistedAbilityGeneration(string composition, string generationJson)
    {
        using var document = JsonDocument.Parse(composition);
        var currentGeneration = document.RootElement.GetProperty("Facts")
            .GetProperty("AbilityGeneration").GetRawText();
        var start = composition.IndexOf(currentGeneration, StringComparison.Ordinal);
        (start >= 0 && composition.LastIndexOf(currentGeneration, StringComparison.Ordinal) == start)
            .Should().BeTrue();
        return composition[..start] + generationJson + composition[(start + currentGeneration.Length)..];
    }

    private static string MalformedApplicationGenerationJson(string invalidTotal)
    {
        var rolls = new (int[] Dice, int Total)[]
        {
            ([6, 6, 6, 1], 18),
            ([5, 5, 4, 2], 14),
            ([4, 4, 4, 1], 12),
            ([3, 3, 2, 1], 8),
            ([6, 3, 2, 1], 11),
            ([5, 4, 3, 2], 12)
        };
        var encodedRolls = rolls.Select((roll, index) =>
        {
            var dice = JsonSerializer.Serialize(roll.Dice);
            if (index == 0 && invalidTotal == "duplicate-total")
            {
                return $"{{\"Dice\":{dice},\"Total\":{roll.Total},\"Total\":{roll.Total}}}";
            }

            if (index == 0 && invalidTotal == "wrong-type-total")
            {
                return $"{{\"Dice\":{dice},\"Total\":\"{roll.Total}\"}}";
            }

            var total = index == 0 && invalidTotal == "inconsistent-total"
                ? roll.Total - 1
                : roll.Total;
            return $"{{\"Dice\":{dice},\"Total\":{total}}}";
        });
        return $"{{\"Method\":\"application-rolls\",\"Rolls\":[{string.Join(",", encodedRolls)}]}}";
    }

    private async Task CorruptColumn(Guid id, string table, string column, object? value)
    {
        var keyColumn = table == "character" ? "id" : "character_id";
        await using var context = await _factory.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken);
        await context.Database.OpenConnectionAsync(testContext.CancellationToken);
        try
        {
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.CommandText = $"UPDATE \"{table}\" SET \"{column}\" = @value WHERE \"{keyColumn}\" = @id";
            AddParameter(command, "@value", value ?? DBNull.Value);
            AddParameter(command, "@id", id);
            (await command.ExecuteNonQueryAsync(testContext.CancellationToken)).Should().Be(1);
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    private async Task<string> CaptureRawState(Guid id)
    {
        await using var context = await _factory.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken);
        await context.Database.OpenConnectionAsync(testContext.CancellationToken);
        try
        {
            var connection = context.Database.GetDbConnection();
            await using var stateCommand = connection.CreateCommand();
            stateCommand.CommandText = """
                SELECT typeof(c.id), quote(c.id), typeof(c.owner_id), quote(c.owner_id),
                       typeof(c.name), quote(c.name), typeof(c.ruleset_id), quote(c.ruleset_id),
                       typeof(b.composition), quote(b.composition), typeof(b.pack_id), quote(b.pack_id),
                       typeof(b.pack_version), quote(b.pack_version), typeof(b.character_element_id), quote(b.character_element_id),
                       typeof(b.navigation_json), quote(b.navigation_json), typeof(b.revision), quote(b.revision),
                       typeof(b.status), quote(b.status), typeof(b.operation_id), quote(b.operation_id),
                       typeof(b.failure), quote(b.failure), typeof(b.sheet), quote(b.sheet),
                       typeof(b.sheet_revision), quote(b.sheet_revision)
                FROM character AS c LEFT JOIN character_build AS b ON b.character_id = c.id
                WHERE c.id = @id
                """;
            AddParameter(stateCommand, "@id", id);
            string state;
            await using (var reader = await stateCommand.ExecuteReaderAsync(testContext.CancellationToken))
            {
                if (!await reader.ReadAsync(testContext.CancellationToken))
                {
                    throw new InvalidOperationException("The saved Character row disappeared during the test.");
                }

                state = string.Join("|", Enumerable.Range(0, reader.FieldCount)
                    .Select(index => reader.IsDBNull(index) ? "<NULL>" : reader.GetValue(index).ToString()));
            }

            await using var receiptCommand = connection.CreateCommand();
            receiptCommand.CommandText = """
                SELECT quote(operation_id), quote(revision), quote(fingerprint), quote(status), quote(failure), quote(sheet)
                FROM character_edit_operations
                WHERE character_id = @id
                ORDER BY revision, operation_id
                """;
            AddParameter(receiptCommand, "@id", id);
            var receipts = new List<string>();
            await using (var reader = await receiptCommand.ExecuteReaderAsync(testContext.CancellationToken))
            {
                while (await reader.ReadAsync(testContext.CancellationToken))
                {
                    receipts.Add(string.Join("|", Enumerable.Range(0, reader.FieldCount)
                        .Select(index => reader.IsDBNull(index) ? "<NULL>" : reader.GetValue(index).ToString())));
                }
            }

            return $"{state}||{string.Join(";", receipts)}";
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    private static void AddParameter(System.Data.Common.DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static void AssertRequiredSchemaProperties(JsonElement schema, params string[] required)
        => schema.GetProperty("required").EnumerateArray().Select(value => value.GetString())
            .Should().Contain(required);

    private static void AssertArrayProperty(JsonElement schema, string property)
        => schema.GetProperty("properties").GetProperty(property).GetProperty("type").GetString()
            .Should().Be("array");

    private async Task Restart(bool withFixture)
    {
        await _factory.DisposeAsync();
        _factory = new(_directory, f04Fixture: withFixture);
        await _factory.InitializeAsync(testContext.CancellationToken);
    }

    private async Task<Guid> CreateAccount(CharacterApplicationFactory factory, string username)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IAccountAdministration>()
            .CreateAsync(username, Password, testContext.CancellationToken);
    }

    private async Task SetSourceState(Guid id, string sourceState)
    {
        var factory = _factory.Services.GetRequiredService<IDbContextFactory<CharactersContext>>();
        await using var context = await factory.CreateDbContextAsync(testContext.CancellationToken);
        var record = await context.Set<CharacterBuildRecord>().SingleAsync(
            item => item.CharacterId == new CharacterId(id), testContext.CancellationToken);
        var composition = JsonNode.Parse(record.Composition)?.AsObject()
            ?? throw new InvalidOperationException("The persisted Character composition is not an object.");
        var facts = composition["Facts"]?.AsObject()
            ?? throw new InvalidOperationException("The persisted Character composition has no facts object.");
        JsonObject AbilityGeneration()
            => facts["AbilityGeneration"]?.AsObject()
                ?? throw new InvalidOperationException("The persisted Character has no ability-generation object.");

        switch (sourceState)
        {
            case "missing":
                facts.Remove("SourceIds");
                break;
            case "null":
                facts["SourceIds"] = null;
                break;
            case "duplicate":
                facts["SourceIds"] = new JsonArray("source:one", "source:one");
                break;
            case "unknown":
                facts["SourceIds"] = new JsonArray("source:not-authorized");
                break;
            case "null-source-element":
                facts["SourceIds"] = new JsonArray((JsonNode?)null);
                break;
            case "unknown-override":
                var overrides = facts["OptionOverrides"]?.AsObject() ?? new JsonObject();
                overrides["not-offered"] = true;
                facts["OptionOverrides"] = overrides;
                break;
            case "null-choice-map":
                facts["Choices"] = null;
                break;
            case "wrong-choice-map":
                facts["Choices"] = 17;
                break;
            case "null-receipt-list":
                facts["Receipts"] = null;
                break;
            case "null-receipt":
                facts["Receipts"] = new JsonArray((JsonNode?)null);
                break;
            case "null-owned-item":
                facts["Receipts"] = new JsonArray(new JsonObject
                {
                    ["SelectionId"] = "fixture:receipt:selection",
                    ["OptionId"] = "fixture:receipt:option",
                    ["Gold"] = 0,
                    ["Items"] = new JsonArray((JsonNode?)null)
                });
                break;
            case "unknown-owned-item":
                facts["Receipts"] = new JsonArray(new JsonObject
                {
                    ["SelectionId"] = "fixture:receipt:selection",
                    ["OptionId"] = "fixture:receipt:option",
                    ["Gold"] = 0,
                    ["Items"] = new JsonArray(new JsonObject
                    {
                        ["Id"] = "fixture:owned:unknown",
                        ["ElementId"] = "fixture:element:unknown",
                        ["Quantity"] = 1
                    })
                });
                break;
            case "null-option-overrides":
                facts["OptionOverrides"] = null;
                break;
            case "wrong-option-overrides":
                facts["OptionOverrides"] = new JsonArray();
                break;
            case "missing-option-overrides":
                facts.Remove("OptionOverrides");
                break;
            case "empty-option-overrides":
                facts["OptionOverrides"] = new JsonObject();
                break;
            case "null-ability-generation":
                facts["AbilityGeneration"] = null;
                break;
            case "null-ability-method":
                AbilityGeneration()["Method"] = null;
                break;
            case "invalid-ability-method":
                AbilityGeneration()["Method"] = "unsupported-method";
                break;
            case "null-ability-rolls":
                AbilityGeneration()["Rolls"] = null;
                break;
            case "invalid-ability-roll-count":
                AbilityGeneration()["Method"] = "application-rolls";
                AbilityGeneration()["Rolls"] = new JsonArray();
                break;
            case "null-ability-roll":
                var rollsWithNull = new JsonArray((JsonNode?)null);
                for (var index = 0; index < 5; index++)
                {
                    rollsWithNull.Add(new JsonObject { ["Dice"] = new JsonArray(1, 2, 3, 4) });
                }

                AbilityGeneration()["Method"] = "application-rolls";
                AbilityGeneration()["Rolls"] = rollsWithNull;
                break;
            case "null-ability-dice":
                var rollsWithNullDice = new JsonArray(new JsonObject { ["Dice"] = null });
                for (var index = 0; index < 5; index++)
                {
                    rollsWithNullDice.Add(new JsonObject { ["Dice"] = new JsonArray(1, 2, 3, 4) });
                }

                AbilityGeneration()["Method"] = "application-rolls";
                AbilityGeneration()["Rolls"] = rollsWithNullDice;
                break;
            case "invalid-ability-dice-count":
                var rollsWithWrongDiceCount = new JsonArray(
                    new JsonObject { ["Dice"] = new JsonArray(1, 2, 3) });
                for (var index = 0; index < 5; index++)
                {
                    rollsWithWrongDiceCount.Add(new JsonObject { ["Dice"] = new JsonArray(1, 2, 3, 4) });
                }

                AbilityGeneration()["Method"] = "application-rolls";
                AbilityGeneration()["Rolls"] = rollsWithWrongDiceCount;
                break;
            case "invalid-ability-die":
                var rollsWithInvalidDie = new JsonArray(
                    new JsonObject { ["Dice"] = new JsonArray(0, 2, 3, 4) });
                for (var index = 0; index < 5; index++)
                {
                    rollsWithInvalidDie.Add(new JsonObject { ["Dice"] = new JsonArray(1, 2, 3, 4) });
                }

                AbilityGeneration()["Method"] = "application-rolls";
                AbilityGeneration()["Rolls"] = rollsWithInvalidDie;
                break;
            case "unsupported-stage":
                (composition["Build"]?.AsObject()
                    ?? throw new InvalidOperationException("The saved composition has no Build."))
                    ["Stage"] = "unsupported-stage";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(sourceState), sourceState, "Unsupported test Source state.");
        }

        record.Composition = composition.ToJsonString();
        await context.SaveChangesAsync(testContext.CancellationToken);
    }

    private async Task<StoredBuild> StoredState(Guid id)
    {
        var factory = _factory.Services.GetRequiredService<IDbContextFactory<CharactersContext>>();
        await using var context = await factory.CreateDbContextAsync(testContext.CancellationToken);
        var record = await context.Set<CharacterBuildRecord>().SingleAsync(
            item => item.CharacterId == new CharacterId(id), testContext.CancellationToken);
        var receiptCount = await context.Set<CharacterEditOperationRecord>().CountAsync(
            item => item.CharacterId == new CharacterId(id), testContext.CancellationToken);
        return new(record.NavigationJson, record.Composition, record.Revision, record.OperationId,
            record.Status, record.PackId, record.PackVersion, receiptCount);
    }

    private sealed record StoredBuild(string? NavigationJson, string Composition, long Revision,
        Guid? OperationId, string Status, string PackId, string PackVersion, int OperationCount);
}

using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Integration;
using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;
using Starlights.Modules.FileManagement.Data;
using Starlights.Modules.Identity.Data;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;
using Starlights.RuleSets.DND5E5.Rules;

namespace Modules.Characters.Integration.Tests;

[TestClass]
public sealed class RefactoredCompleteFighterSheetIntegrationTests(TestContext testContext)
{
    private const string _selection = "srd521:character:default/class";
    private const string _fighter = "srd521:class:fighter";
    private readonly IdentityDriverContext _identityContext = new();
    private IntegrationTestEnvironment _environment = null!;
    private IntegrationHostBuilder _builder = null!;
    private IntegrationHost _host = null!;
    private HttpClient _owner = null!;

    [TestInitialize]
    public async Task Initialize()
    {
        _environment = new IntegrationTestEnvironment();
        _builder = CreateHostBuilder();
        await InitializeDatabases(_environment.DataDirectory, testContext.CancellationToken);
        _host = _builder.Build();

        var identity = _host.GetDriver<IdentityDriver>();
        await identity.CreateAccount();
        await identity.CreateAccount("other");
        _owner = await identity.SignIn();
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        _owner?.Dispose();

        if (_host is not null)
        {
            await _host.DisposeAsync();
        }

        if (_environment is not null)
        {
            await _environment.DisposeAsync();
        }
    }

    [TestMethod]
    public async Task InitializationMeasure()
    {
        await _host.DisposeAsync();
        await InitializeDatabases(_environment.DataDirectory, testContext.CancellationToken);
        _host = _builder.Build();
        using var owner = await SignIn("owner");

        Assert.IsFalse(string.IsNullOrWhiteSpace(owner.BaseAddress?.ToString()));
    }

    [TestMethod]
    public async Task REFACTORED_CompleteFighterSheetRequiresDecisionsAndTracksArmedLevelRestoration()
    {
        var owner = _owner;
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5",
            PackId = "srd-5.2.1-f05",
            PackVersion = "1.3.0",
            CharacterElementId = "srd521:character:default",
            Name = "Complete fighter"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync(testContext.CancellationToken));
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        var state = (await owner.GetFromJsonAsync<CharacterBuildResponse>($"/api/characters/{id}/build",
            testContext.CancellationToken))!;
        async Task Choose(string suffix, params string[] answers)
        {
            var selection = state.Selections.Single(item => MatchesMasterySelection(item.Id, suffix));
            state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
                state.Revision, Guid.NewGuid(), selection.Id, answers));
        }

        await Choose("/class", _fighter);
        await Choose("/species", "srd521:species:human");
        await Choose("/background", "srd521:background:soldier");
        await Choose("/size", "srd521:size:medium");
        state = await Action(owner, id, "ability-scores", new AssignCharacterAbilitiesRequest(state.Revision, Guid.NewGuid(),
            new()
            {
                ["strength"] = 15,
                ["dexterity"] = 14,
                ["constitution"] = 13,
                ["intelligence"] = 8,
                ["wisdom"] = 10,
                ["charisma"] = 12
            }));
        await Choose("/ability-increases", "srd521:soldier-increases:str-con");
        await Choose("/skills", "srd521:skill:insight", "srd521:skill:survival");
        await Choose("/skillful", "srd521:skill:perception");
        await Choose("/gaming-set", "srd521:gaming-set:dice");
        await Choose("/versatile", "srd521:origin-feat:alert");
        await Choose("/fighting-style", "srd521:fighting-style:defense");
        await Choose("/masteries", "srd521:mastery:greatclub", "srd521:mastery:flail", "srd521:mastery:spear");
        await Choose("/languages", "srd521:language:dwarvish", "srd521:language:elvish");
        foreach (var selection in state.Selections.Where(item => item.Id.EndsWith("/equipment", StringComparison.Ordinal)).ToArray())
        {
            var option = selection.Options.Single(item => item.Id.EndsWith(":a", StringComparison.Ordinal));
            state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
                state.Revision, Guid.NewGuid(), selection.Id, [option.Id]));
            state = await Action(owner, id, "equipment-claims",
                new ClaimCharacterEquipmentRequest(state.Revision, Guid.NewGuid(), selection.Id));
        }

        state.OwnedItems.Should().NotContain(item => item.Name == "Greatclub");
        var saved = await ReadStored(id);
        var entry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition(saved.Composition))
            .Advancement!.Entries.Single().EntryId);
        var pin = new CharacterContentBinding("srd-5.2.1-f05", "1.3.0", "srd521:character:default");
        using (var level = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 4,
                       Enumerable.Range(2, 3).Select(value => new FighterFixedGainRequest(value, FixedGainMethod.Fixed)).ToArray())))
        {
            level.StatusCode.Should().Be(HttpStatusCode.OK, await level.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        state = (await owner.GetFromJsonAsync<CharacterBuildResponse>($"/api/characters/{id}/build", testContext.CancellationToken))!;
        state.SheetReady.Should().BeFalse();
        await Choose("/masteries", "srd521:mastery:greatclub", "srd521:mastery:flail",
            "srd521:mastery:spear", "srd521:mastery:javelin");
        var subclass = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:3"], "subclass");
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), subclass, ["srd521:subclass:champion"]));
        var selectionId = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:4"], "advancement");
        const string feat = "srd521:general-feat:ability-score-improvement";
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), selectionId, [feat]));
        state.SheetReady.Should().BeFalse();
        var edit = new FighterAbilityIncreaseEditRequest(state.Revision, pin, Guid.NewGuid(), selectionId, feat,
            "ability-increase", [new("srd521:ability:constitution", 2)]);
        using (var numeric = await Write(owner, $"/api/characters/{id}/advancement/ability-increases", edit))
        {
            numeric.StatusCode.Should().Be(HttpStatusCode.OK, await numeric.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await numeric.Content.ReadAsStringAsync(testContext.CancellationToken));
            var build = json.RootElement.GetProperty("build");
            build.GetProperty("sheetReady").GetBoolean().Should().BeTrue(
                $"completion: {build.GetProperty("completionIssues")}; readiness: {build.GetProperty("readinessIssues")}");
            build.GetProperty("sheet").GetProperty("statistics").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == "hit-points")
                .GetProperty("value").GetInt32().Should().Be(40);
        }

        saved = await ReadStored(id);
        state = (await owner.GetFromJsonAsync<CharacterBuildResponse>($"/api/characters/{id}/build", testContext.CancellationToken))!;
        state.SheetReady.Should().BeTrue();
        state.Sheet.Should().NotBeNull();
        using (var lower = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 1, [])))
        {
            lower.StatusCode.Should().Be(HttpStatusCode.OK, await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("sheetReady").GetBoolean().Should().BeFalse();
            json.RootElement.GetProperty("build").GetProperty("sheet").ValueKind.Should().Be(JsonValueKind.Null);
        }

        var lowered = await ReadStored(id);
        using (var restore = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(lowered.Revision, pin, Guid.NewGuid(), entry, 4, [])))
        {
            restore.StatusCode.Should().Be(HttpStatusCode.OK, await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("sheetReady").GetBoolean().Should().BeTrue();
            json.RootElement.GetProperty("build").GetProperty("sheet").GetProperty("statistics").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == "hit-points")
                .GetProperty("value").GetInt32().Should().Be(40);
        }

        saved = await ReadStored(id);
        using (var level = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 20,
                       Enumerable.Range(5, 16).Select(value => new FighterFixedGainRequest(value, FixedGainMethod.Fixed)).ToArray())))
        {
            level.StatusCode.Should().Be(HttpStatusCode.OK, await level.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        state = (await owner.GetFromJsonAsync<CharacterBuildResponse>($"/api/characters/{id}/build", testContext.CancellationToken))!;
        await Choose("/masteries", "srd521:mastery:greatclub", "srd521:mastery:flail", "srd521:mastery:spear",
            "srd521:mastery:greatsword", "srd521:mastery:javelin", "srd521:mastery:shortbow");
        var style = FighterChoiceIdentity.Selection(entry,
            [_fighter, "srd521:subclass:champion", "subclass-level:7"], "fighting-style");
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), style, ["srd521:fighting-style:archery"]));
        foreach (var (level, ability) in new[]
        {
            (6, "dexterity"), (8, "strength"), (12, "intelligence"),
            (14, "wisdom"), (16, "charisma"), (19, "dexterity")
        })
        {
            var parent = FighterChoiceIdentity.Selection(entry, [_fighter, $"class-level:{level}"], "advancement");
            state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
                state.Revision, Guid.NewGuid(), parent, [feat]));
            using var numeric = await Write(owner, $"/api/characters/{id}/advancement/ability-increases",
                new FighterAbilityIncreaseEditRequest(state.Revision, pin, Guid.NewGuid(), parent, feat,
                    "ability-increase", [new($"srd521:ability:{ability}", 2)]));
            numeric.StatusCode.Should().Be(HttpStatusCode.OK, await numeric.Content.ReadAsStringAsync(testContext.CancellationToken));
            state = (await owner.GetFromJsonAsync<CharacterBuildResponse>($"/api/characters/{id}/build", testContext.CancellationToken))!;
        }

        state.SheetReady.Should().BeTrue();
        var armor = state.OwnedItems.Single(item => item.Name == "Chain Mail");
        var sword = state.OwnedItems.Single(item => item.Name == "Greatsword");
        var bow = state.OwnedItems.Single(item => item.Name == "Shortbow");
        state = await Action(owner, id, "equipment",
            new EquipCharacterRequest(state.Revision, Guid.NewGuid(), armor.Id, null));
        using (var swordEdit = await Write(owner, $"/api/characters/{id}/advancement/wield",
                   new FighterWieldEditRequest(state.Revision, pin, Guid.NewGuid(), sword.Id, null)))
        {
            swordEdit.StatusCode.Should().Be(HttpStatusCode.OK, await swordEdit.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await swordEdit.Content.ReadAsStringAsync(testContext.CancellationToken));
            var sheet = json.RootElement.GetProperty("build").GetProperty("sheet");
            json.RootElement.GetProperty("build").GetProperty("sheetReady").GetBoolean().Should().BeTrue();
            sheet.GetProperty("statistics").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == "armor-class").GetProperty("value").GetInt32().Should().Be(17);
            var attack = sheet.GetProperty("attacks")[0];
            attack.GetProperty("toHit").GetInt32().Should().Be(10);
            attack.GetProperty("damage").GetString().Should().Be("2d6+4 slashing");
            attack.GetProperty("mastery").GetString().Should().Be("Graze");
        }

        saved = await ReadStored(id);
        using (var bowEdit = await Write(owner, $"/api/characters/{id}/advancement/wield",
                   new FighterWieldEditRequest(saved.Revision, pin, Guid.NewGuid(), bow.Id, null)))
        {
            bowEdit.StatusCode.Should().Be(HttpStatusCode.OK, await bowEdit.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await bowEdit.Content.ReadAsStringAsync(testContext.CancellationToken));
            var attack = json.RootElement.GetProperty("build").GetProperty("sheet").GetProperty("attacks")[0];
            attack.GetProperty("toHit").GetInt32().Should().Be(12);
            attack.GetProperty("damage").GetString().Should().Be("1d6+4 piercing");
            var contributions = json.RootElement.GetProperty("partialResults").GetProperty("weaponAttacks")[0]
                .GetProperty("contributions").EnumerateArray();
            contributions.Should().Contain(item => item.GetProperty("kind").GetString() == "feat"
                && item.GetProperty("value").GetInt32() == 2);
        }

        using (var read = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            read.StatusCode.Should().Be(HttpStatusCode.OK, await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            var sheet = json.RootElement.GetProperty("build").GetProperty("sheet");
            sheet.GetProperty("statistics").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == "hit-points")
                .GetProperty("value").GetInt32().Should().Be(184);
            sheet.GetProperty("statistics").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == "fighter-attack-action-on-own-turn-attacks")
                .GetProperty("value").GetInt32().Should().Be(4);
        }

        var complete = await ReadStored(id);
        complete.Sheet.Should().NotBeNull();
        using (var cached = JsonDocument.Parse(complete.Sheet!))
        {
            cached.RootElement.GetProperty("Attacks")[0].GetProperty("Damage").GetString().Should().Be("1d6+4 piercing");
        }

        var common = (await owner.GetFromJsonAsync<CharacterBuildResponse>($"/api/characters/{id}/build",
            testContext.CancellationToken))!;
        common.SheetReady.Should().BeTrue();
        common.Sheet!.Attacks.Single().ToHit.Should().Be(12);
        // Start from the genuinely complete armed sheet, not merely an incomplete
        // level-19 fixture. A stale pre-Boon cache cannot promote the new result.
        var epicSelection = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:19"], "advancement");
        const string truesight = "srd521:epic-boon:truesight";
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            complete.Revision, Guid.NewGuid(), epicSelection, [truesight]));
        using (var senseEdit = await Write(owner, $"/api/characters/{id}/advancement/ability-increases",
                   new FighterAbilityIncreaseEditRequest(state.Revision, pin, Guid.NewGuid(), epicSelection,
                       truesight, "ability-increase", [new("srd521:ability:dexterity", 1)])))
        {
            senseEdit.StatusCode.Should().Be(HttpStatusCode.OK, await senseEdit.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await senseEdit.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("buildComplete").GetBoolean().Should().BeTrue();
            json.RootElement.GetProperty("build").GetProperty("sheetReady").GetBoolean().Should().BeFalse();
            json.RootElement.GetProperty("build").GetProperty("sheet").ValueKind.Should().Be(JsonValueKind.Null);
            json.RootElement.GetProperty("partialResults").GetProperty("featSenses")[0].GetProperty("rangeFeet").GetInt32().Should().Be(60);
            json.RootElement.GetProperty("partialResults").GetProperty("weaponAttacks")[0].GetProperty("state").GetString().Should().Be("resolved");
        }

        var sensed = await ReadStored(id);
        sensed.Sheet.Should().BeNull();
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
                         .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Sheet = complete.Sheet;
            await context.SaveChangesAsync(testContext.CancellationToken);
        }

        var sensedBuild = (await owner.GetFromJsonAsync<CharacterBuildResponse>($"/api/characters/{id}/build",
            testContext.CancellationToken))!;
        sensedBuild.BuildComplete.Should().BeTrue();
        sensedBuild.SheetReady.Should().BeFalse();
        sensedBuild.Sheet.Should().BeNull();
        sensedBuild.ReadinessIssues.Should().Contain(issue => issue.Code == "sense.sheet-projection-unavailable");
        using (var sensedRead = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            sensedRead.StatusCode.Should().Be(HttpStatusCode.OK);
            var envelope = (await sensedRead.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!;
            envelope.Build.SheetReady.Should().BeFalse();
            envelope.Build.Sheet.Should().BeNull();
            envelope.PartialResults.FeatSenses.Should().ContainSingle(item => item.RangeFeet == 60);
        }

        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            sensed.Revision, Guid.NewGuid(), epicSelection, [feat]));
        state.SheetReady.Should().BeTrue();
        complete = await ReadStored(id);
        _owner.Dispose();
        await _host.DisposeAsync();
        await InitializeDatabases(_environment.DataDirectory, testContext.CancellationToken);
        _host = _builder.Build();
        using var reopened = await SignIn("owner");
        using var reopenedRead = await reopened.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        reopenedRead.StatusCode.Should().Be(HttpStatusCode.OK, await reopenedRead.Content.ReadAsStringAsync(testContext.CancellationToken));
        using var reopenedJson = JsonDocument.Parse(await reopenedRead.Content.ReadAsStringAsync(testContext.CancellationToken));
        reopenedJson.RootElement.GetProperty("build").GetProperty("sheetReady").GetBoolean().Should().BeTrue();
        reopenedJson.RootElement.GetProperty("build").GetProperty("sheet").GetProperty("statistics").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == "hit-points")
            .GetProperty("value").GetInt32().Should().Be(184);
        reopenedJson.RootElement.GetProperty("build").GetProperty("sheet").GetProperty("attacks")[0]
            .GetProperty("toHit").GetInt32().Should().Be(12);
        (await ReadStored(id)).Should().Be(complete);
        using (var lower = await Write(reopened, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(complete.Revision, pin, Guid.NewGuid(), entry, 2, [])))
        {
            lower.StatusCode.Should().Be(HttpStatusCode.OK, await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("sheetReady").GetBoolean().Should().BeFalse();
            json.RootElement.GetProperty("build").GetProperty("sheet").ValueKind.Should().Be(JsonValueKind.Null);
        }

        var reduced = await ReadStored(id);
        using var restored = await Write(reopened, $"/api/characters/{id}/advancement",
            new FighterAdvancementEditRequest(reduced.Revision, pin, Guid.NewGuid(), entry, 20, []));
        restored.StatusCode.Should().Be(HttpStatusCode.OK, await restored.Content.ReadAsStringAsync(testContext.CancellationToken));
        using var restoredJson = JsonDocument.Parse(await restored.Content.ReadAsStringAsync(testContext.CancellationToken));
        restoredJson.RootElement.GetProperty("build").GetProperty("sheetReady").GetBoolean().Should().BeTrue();
        restoredJson.RootElement.GetProperty("build").GetProperty("sheet").GetProperty("attacks")[0]
            .GetProperty("toHit").GetInt32().Should().Be(12);
        // Keep the same owned bow and retained advancement while decreasing through
        // the reference thresholds. Mastery capacity changes with Fighter level.
        var masteries = new[] { "srd521:mastery:greatclub", "srd521:mastery:flail", "srd521:mastery:spear",
            "srd521:mastery:greatsword", "srd521:mastery:javelin", "srd521:mastery:shortbow" };
        foreach (var (level, count, hp, toHit) in new[]
        {
            (17, 6, 157, 11), (13, 5, 121, 10), (11, 5, 103, 9), (5, 4, 49, 5), (1, 3, 12, 4)
        })
        {
            var before = await ReadStored(id);
            using (var step = await Write(reopened, $"/api/characters/{id}/advancement",
                       new FighterAdvancementEditRequest(before.Revision, pin, Guid.NewGuid(), entry, level, [])))
            {
                step.StatusCode.Should().Be(HttpStatusCode.OK, await step.Content.ReadAsStringAsync(testContext.CancellationToken));
            }

            var current = (await reopened.GetFromJsonAsync<CharacterBuildResponse>($"/api/characters/{id}/build",
                testContext.CancellationToken))!;
            var mastery = current.Selections.Single(item => MatchesMasterySelection(item.Id, "/masteries"));
            if (mastery.RecordedAnswers.Count != count)
            {
                current = await Action(reopened, id, "choices", new RecordCharacterChoiceRequest(
                    current.Revision, Guid.NewGuid(), mastery.Id, masteries.Take(count).ToArray()));
            }

            current.SheetReady.Should().BeTrue($"at level {level}: {string.Join(", ", current.ReadinessIssues.Select(issue => issue.Code))}");
            current.Sheet!.Statistics.Single(item => item.Id == "hit-points").Value.Should().Be(hp, $"at level {level}");
            current.Sheet.Attacks.Single().ToHit.Should().Be(toHit, $"at level {level}");
            current.Sheet.Statistics.Single(item => item.Id == "armor-class").Value.Should().Be(17);
        }

        var atOne = await ReadStored(id);
        using (var restoreTwenty = await Write(reopened, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(atOne.Revision, pin, Guid.NewGuid(), entry, 20, [])))
        {
            restoreTwenty.StatusCode.Should().Be(HttpStatusCode.OK, await restoreTwenty.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var afterTwenty = (await reopened.GetFromJsonAsync<CharacterBuildResponse>($"/api/characters/{id}/build",
            testContext.CancellationToken))!;
        var restoredMastery = afterTwenty.Selections.Single(item => MatchesMasterySelection(item.Id, "/masteries"));
        afterTwenty = await Action(reopened, id, "choices", new RecordCharacterChoiceRequest(
            afterTwenty.Revision, Guid.NewGuid(), restoredMastery.Id, masteries));
        afterTwenty.SheetReady.Should().BeTrue();
        afterTwenty.Sheet!.Statistics.Single(item => item.Id == "hit-points").Value.Should().Be(184);
        afterTwenty.Sheet.Attacks.Single().ToHit.Should().Be(12);
        var restoredState = await ReadStored(id);
        using var clear = await Write(reopened, $"/api/characters/{id}/advancement/wield/clear-intent",
            new FighterClearWieldEditRequest(restoredState.Revision, pin, Guid.NewGuid(), bow.Id));
        clear.StatusCode.Should().Be(HttpStatusCode.OK, await clear.Content.ReadAsStringAsync(testContext.CancellationToken));
        using var clearedJson = JsonDocument.Parse(await clear.Content.ReadAsStringAsync(testContext.CancellationToken));
        clearedJson.RootElement.GetProperty("build").GetProperty("sheetReady").GetBoolean().Should().BeFalse();
        clearedJson.RootElement.GetProperty("build").GetProperty("sheet").ValueKind.Should().Be(JsonValueKind.Null);
        (await ReadStored(id)).Sheet.Should().BeNull();
    }

    private IntegrationHostBuilder CreateHostBuilder()
    {
        return new IntegrationHostBuilder()
            .WithDriverAssemblies(typeof(IdentityDriver).Assembly)
            .WithTestContext(testContext, TimeSpan.FromMinutes(10))
            .WithTestEnvironment(_environment)
            .WithRealAuthentication()
            .ConfigureServices(services =>
            {
                services.AddSingleton(testContext);
                services.AddSingleton(_identityContext);
                services.AddSingleton(provider => (IntegrationHost)provider.GetRequiredService<IIntegrationHost>());
                services.RemoveAll<DbContextOptions<CharactersContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<CharactersContext>>();
                services.AddDbContextFactory<CharactersContext>((provider, options) =>
                {
                    options.UseSqlite(GetConnectionString(provider, "characters.db"));
                    options.AddInterceptors(provider.GetRequiredService<CharacterOwnershipInterceptor>());
                });
                services.RemoveAll<DbContextOptions<IdentityContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<IdentityContext>>();
                services.AddDbContext<IdentityContext>((provider, options) =>
                    options.UseSqlite(GetConnectionString(provider, "identity.db")));
                services.RemoveAll<DbContextOptions<FileManagementContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<FileManagementContext>>();
                services.AddDbContext<FileManagementContext>((provider, options) =>
                    options.UseSqlite(GetConnectionString(provider, "files.db")));
            });
    }

    private static async Task InitializeDatabases(string directory, CancellationToken cancellationToken)
    {
        await using var identity = new IdentityContext(new DbContextOptionsBuilder<IdentityContext>()
            .UseSqlite($"Data Source={Path.Combine(directory, "identity.db")};Pooling=False").Options);
        await identity.Database.EnsureCreatedAsync(cancellationToken);
        await using var characters = new CharactersContext(new DbContextOptionsBuilder<CharactersContext>()
            .UseSqlite($"Data Source={Path.Combine(directory, "characters.db")};Pooling=False").Options);
        await characters.Database.EnsureCreatedAsync(cancellationToken);
        await using var files = new FileManagementContext(new DbContextOptionsBuilder<FileManagementContext>()
            .UseSqlite($"Data Source={Path.Combine(directory, "files.db")};Pooling=False").Options);
        await files.Database.EnsureCreatedAsync(cancellationToken);
    }

    private static string GetConnectionString(IServiceProvider provider, string databaseFileName)
    {
        var directory = provider.GetRequiredService<IntegrationHostOptions>().DataDirectory
            ?? throw new InvalidOperationException("The integration data directory is missing.");
        return $"Data Source={Path.Combine(directory, databaseFileName)};Pooling=False";
    }

    private Task<HttpClient> SignIn(string username)
    {
        return _host.GetDriver<IdentityDriver>().SignIn(username);
    }

    private async Task<CharacterBuildResponse> Action(HttpClient browser, Guid id, string action, ICharacterEditRequest body)
    {
        using var response = await Write(browser, $"/api/characters/{id}/{action}", body);
        response.StatusCode.Should().Be(HttpStatusCode.OK,
            await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken))!;
    }

    private Task<HttpResponseMessage> Write(HttpClient browser, string path, object body)
    {
        return _host.GetDriver<IdentityDriver>().Write(browser, path, body);
    }

    private async Task<Stored> ReadStored(Guid id)
    {
        await using var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken);
        var characterId = new CharacterId(id);
        var record = await context.Set<CharacterBuildRecord>().SingleAsync(row => row.CharacterId == characterId,
            testContext.CancellationToken);
        var count = await context.Set<CharacterEditOperationRecord>().CountAsync(row => row.CharacterId == characterId,
            testContext.CancellationToken);
        return new(record.Composition, record.Revision, count, record.Sheet);
    }

    private static bool MatchesMasterySelection(string selectionId, string suffix)
    {
        return selectionId.EndsWith(suffix, StringComparison.Ordinal)
        || (suffix == "/masteries" && FighterChoiceIdentity.TryReadSelection(selectionId, out var origin)
            && origin?.DecisionId == "masteries");
    }

    private sealed record Stored(string Composition, long Revision, int ReceiptCount, string? Sheet);

}

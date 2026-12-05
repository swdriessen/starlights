using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Integration;
using Starlights.Integration.Authentication;
using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.Drivers.Characters.Notifications;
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
using SharedCharacterCreationDriver = Starlights.Integration.Drivers.Characters.Manage.CharacterCreationDriver;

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
    private HttpClient _userClient = null!;

    [TestInitialize]
    public async Task Initialize()
    {
        using var timing = new TimingScope(testContext, "Setup.Total");
        // create a new integration test environment
        _environment = new IntegrationTestEnvironment();

        // configure the integration host builder with necessary services and database contexts
        _builder = new IntegrationHostBuilder()
            .WithDriverAssemblies(typeof(IdentityDriver).Assembly,
            typeof(CharacterNotificationsDriver).Assembly,
             typeof(RefactoredCompleteFighterSheetIntegrationTests).Assembly)
            .WithTestContext(testContext, TimeSpan.FromMinutes(10))
            .WithTestEnvironment(_environment)
            .WithRealAuthentication()
            .WithTelemetryEnvironment(telemetry => telemetry
                .WithConsoleActivityProcessor()
                .WithConsoleMetricExporter()
                .WithAspireDashboard())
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

        // initialize databases and build host
        using (new TimingScope(testContext, "Setup.Databases"))
        {
            await InitializeDatabases(_environment.DataDirectory, testContext.CancellationToken);
        }

        using (new TimingScope(testContext, "Setup.Host"))
        {
            _host = _builder.Build();
        }

        var identity = _host.GetDriver<IdentityDriver>();
        using (new TimingScope(testContext, "Setup.Accounts"))
        {
            await identity.CreateAccount("owner");
            await identity.CreateAccount("other");
        }

        using (new TimingScope(testContext, "Setup.SignIn"))
        {
            _userClient = await identity.SignIn();
        }
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        using var timing = new TimingScope(testContext, "Cleanup.Total");
        _userClient?.Dispose();

        if (_host is not null)
        {
            using var hostTiming = new TimingScope(testContext, "Cleanup.Host");
            await _host.DisposeAsync();
        }

        if (_environment is not null)
        {
            using var storageTiming = new TimingScope(testContext, "Cleanup.Storage");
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
    public async Task Demo1CreateNewCharacter()
    {
        var notifications = _host.GetDriver<CharacterNotificationsDriver>();
        await using var events = await notifications.ListenAsync(_userClient);

        // arrange
        var creation = _host.GetDriver<SharedCharacterCreationDriver>();
        var characters = _host.GetDriver<CharacterCreationDriver>();
        var request = new CreateCharacterRequest
        {
            RulesetId = "DND5E5",
            PackId = "srd-5.2.1-f05",
            PackVersion = "1.3.0",
            CharacterElementId = "srd521:character:default",
            Name = "Complete fighter"
        };

        // act
        var characterId = await creation.Create(_userClient, request);
        await events.WaitForEventsAsync<CharacterCreatedNotification>(item => item.CharacterId == characterId);

        // assert        
        var saved = await characters.GetBuild(_userClient, characterId);
        Assert.IsNotNull(saved);
        saved.CharacterId.Should().Be(characterId);
    }

    [TestMethod]
    [DoNotParallelize] // Production EF diagnostic instrumentation observes all hosts in this process.
    public async Task Demo2()
    {
        using var timing = new TimingScope(testContext, "Demo2.Body");
        // arrange
        _userClient.Dispose();
        await _host.DisposeAsync();
        _host = _builder.WithTelemetryEnvironment(telemetry => telemetry
            .WithConsoleActivityProcessor()
            .WithConsoleMetricExporter()
            .WithAspireDashboard()
            .WithEntityFrameworkCoreInstrumentation()).Build();
        _userClient = await SignIn("owner");
        _host.Services.GetRequiredService<IntegrationTelemetryEnvironment>().UseAspireDashboard.Should().BeTrue();
        var traceId = ActivityTraceId.CreateRandom();
        _userClient.DefaultRequestHeaders.Add("traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-01");
        var spans = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name is "Starlights.Modules.Characters"
                or "Microsoft.AspNetCore" or "OpenTelemetry.Instrumentation.EntityFrameworkCore",
            ActivityStopped = activity =>
            {
                if (activity.TraceId == traceId)
                {
                    spans.Enqueue(activity);
                }
            }
        };
        ActivitySource.AddActivityListener(listener);
        var characters = _host.GetDriver<CharacterCreationDriver>();
        var ruleset = _host.GetDriver<RulesetDriver>();
        using var create = await characters.Create(_userClient, new CreateCharacterRequest
        {
            RulesetId = "DND5E5",
            PackId = "srd-5.2.1-f05",
            PackVersion = "1.3.0",
            CharacterElementId = "srd521:character:default",
            Name = "Complete fighter"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync(testContext.CancellationToken));
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        var state = (await characters.GetBuild(_userClient, id))!;

        // act
        await ruleset.RegisterClass(_userClient, id, state, _fighter);
        using var read = await ruleset.GetBuild(_userClient, id);

        // assert
        read.StatusCode.Should().Be(HttpStatusCode.OK, await read.Content.ReadAsStringAsync(testContext.CancellationToken));
        var build = (await read.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!;
        var primaryClass = build.Advancement.Entries.Should().ContainSingle().Subject;
        primaryClass.ClassElementId.Should().Be(_fighter);
        primaryClass.IsPrimary.Should().BeTrue();
        primaryClass.Active.Should().BeTrue();

        var creation = spans.Should().ContainSingle(span => span.OperationName == "Character.Create").Subject;
        var request = spans.Should().ContainSingle(span => span.SpanId == creation.ParentSpanId).Subject;
        request.Kind.Should().Be(ActivityKind.Server);
        request.TraceId.Should().Be(creation.TraceId);
        var persistence = spans.Should().ContainSingle(span => span.OperationName == "Character.Persistence.Create").Subject;
        persistence.ParentSpanId.Should().Be(creation.SpanId);
        var commands = spans.Where(span => span.Source.Name == "OpenTelemetry.Instrumentation.EntityFrameworkCore").ToArray();
        commands.Should().Contain(span => span.ParentSpanId == persistence.SpanId && span.TraceId == creation.TraceId);
        commands.Should().OnlyContain(span => span.DisplayName == "Database.Command"
            && span.Duration >= TimeSpan.Zero
            && span.TagObjects.All(tag => tag.Key == "db.system" || tag.Key == "db.system.name"));
        spans.Should().Contain(span => span.OperationName == "Character.Build.Mutate" && span.Status == ActivityStatusCode.Ok);
        spans.Should().Contain(span => span.OperationName == "Character.Build.Calculate" && span.Status == ActivityStatusCode.Ok);
        spans.Should().Contain(span => span.OperationName == "Character.Advancement.Project");
        var reads = spans.Where(span => span.OperationName == "Character.Persistence.Read").ToArray();
        reads.Should().NotBeEmpty();
        foreach (var persistenceRead in reads)
        {
            spans.Should().Contain(span => span.OperationName == "Character.Persistence.ReadSnapshot"
                && span.ParentSpanId == persistenceRead.SpanId && span.TraceId == persistenceRead.TraceId
                && span.Kind == ActivityKind.Client && span.Status == ActivityStatusCode.Ok);
        }
    }

    [TestMethod]
    public async Task REFACTORED_CompleteFighterSheetRequiresDecisionsAndTracksArmedLevelRestoration()
    {
        var owner = _userClient;
        var characters = _host.GetDriver<CharacterCreationDriver>();
        var ruleset = _host.GetDriver<RulesetDriver>();
        using var create = await characters.Create(owner, new CreateCharacterRequest
        {
            RulesetId = "DND5E5",
            PackId = "srd-5.2.1-f05",
            PackVersion = "1.3.0",
            CharacterElementId = "srd521:character:default",
            Name = "Complete fighter"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync(testContext.CancellationToken));
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        var state = (await characters.GetBuild(owner, id))!;

        state = await ruleset.RegisterClass(owner, id, state, _fighter);
        state = await ruleset.ChooseSpecies(owner, id, state, "srd521:species:human");
        state = await ruleset.ChooseBackground(owner, id, state, "srd521:background:soldier");
        state = await ruleset.ChooseSize(owner, id, state, "srd521:size:medium");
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
        state = await ruleset.ChooseAbilityIncreases(owner, id, state, "srd521:soldier-increases:str-con");
        state = await ruleset.ChooseSkills(owner, id, state, "srd521:skill:insight", "srd521:skill:survival");
        state = await ruleset.ChooseSkillful(owner, id, state, "srd521:skill:perception");
        state = await ruleset.ChooseGamingSet(owner, id, state, "srd521:gaming-set:dice");
        state = await ruleset.ChooseVersatile(owner, id, state, "srd521:origin-feat:alert");
        state = await ruleset.ChooseFightingStyle(owner, id, state, "srd521:fighting-style:defense");
        state = await ruleset.ChooseMasteries(owner, id, state, "srd521:mastery:greatclub", "srd521:mastery:flail", "srd521:mastery:spear");
        state = await ruleset.ChooseLanguages(owner, id, state, "srd521:language:dwarvish", "srd521:language:elvish");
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
        using (var level = await ruleset.Advance(owner, id,
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 4,
                       Enumerable.Range(2, 3).Select(value => new FighterFixedGainRequest(value, FixedGainMethod.Fixed)).ToArray())))
        {
            level.StatusCode.Should().Be(HttpStatusCode.OK, await level.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        state = (await characters.GetBuild(owner, id))!;
        state.SheetReady.Should().BeFalse();
        state = await ruleset.ChooseMasteries(owner, id, state, "srd521:mastery:greatclub", "srd521:mastery:flail",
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
        using (var numeric = await ruleset.IncreaseAbilities(owner, id, edit))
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
        state = (await characters.GetBuild(owner, id))!;
        state.SheetReady.Should().BeTrue();
        state.Sheet.Should().NotBeNull();
        using (var lower = await ruleset.Advance(owner, id,
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 1, [])))
        {
            lower.StatusCode.Should().Be(HttpStatusCode.OK, await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("sheetReady").GetBoolean().Should().BeFalse();
            json.RootElement.GetProperty("build").GetProperty("sheet").ValueKind.Should().Be(JsonValueKind.Null);
        }

        var lowered = await ReadStored(id);
        using (var restore = await ruleset.Advance(owner, id,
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
        using (var level = await ruleset.Advance(owner, id,
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 20,
                       Enumerable.Range(5, 16).Select(value => new FighterFixedGainRequest(value, FixedGainMethod.Fixed)).ToArray())))
        {
            level.StatusCode.Should().Be(HttpStatusCode.OK, await level.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        state = (await characters.GetBuild(owner, id))!;
        state = await ruleset.ChooseMasteries(owner, id, state, "srd521:mastery:greatclub", "srd521:mastery:flail", "srd521:mastery:spear",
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
            using var numeric = await ruleset.IncreaseAbilities(owner, id,
                new FighterAbilityIncreaseEditRequest(state.Revision, pin, Guid.NewGuid(), parent, feat,
                    "ability-increase", [new($"srd521:ability:{ability}", 2)]));
            numeric.StatusCode.Should().Be(HttpStatusCode.OK, await numeric.Content.ReadAsStringAsync(testContext.CancellationToken));
            state = (await characters.GetBuild(owner, id))!;
        }

        state.SheetReady.Should().BeTrue();
        var armor = state.OwnedItems.Single(item => item.Name == "Chain Mail");
        var sword = state.OwnedItems.Single(item => item.Name == "Greatsword");
        var bow = state.OwnedItems.Single(item => item.Name == "Shortbow");
        state = await Action(owner, id, "equipment",
            new EquipCharacterRequest(state.Revision, Guid.NewGuid(), armor.Id, null));
        using (var swordEdit = await ruleset.Wield(owner, id,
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
        using (var bowEdit = await ruleset.Wield(owner, id,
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

        using (var read = await ruleset.GetBuild(owner, id))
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

        var common = (await characters.GetBuild(owner, id))!;
        common.SheetReady.Should().BeTrue();
        common.Sheet!.Attacks.Single().ToHit.Should().Be(12);
        // Start from the genuinely complete armed sheet, not merely an incomplete
        // level-19 fixture. A stale pre-Boon cache cannot promote the new result.
        var epicSelection = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:19"], "advancement");
        const string truesight = "srd521:epic-boon:truesight";
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            complete.Revision, Guid.NewGuid(), epicSelection, [truesight]));
        using (var senseEdit = await ruleset.IncreaseAbilities(owner, id,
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

        var sensedBuild = (await characters.GetBuild(owner, id))!;
        sensedBuild.BuildComplete.Should().BeTrue();
        sensedBuild.SheetReady.Should().BeFalse();
        sensedBuild.Sheet.Should().BeNull();
        sensedBuild.ReadinessIssues.Should().Contain(issue => issue.Code == "sense.sheet-projection-unavailable");
        using (var sensedRead = await ruleset.GetBuild(owner, id))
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
        _userClient.Dispose();
        await _host.DisposeAsync();
        await InitializeDatabases(_environment.DataDirectory, testContext.CancellationToken);
        _host = _builder.Build();
        characters = _host.GetDriver<CharacterCreationDriver>();
        ruleset = _host.GetDriver<RulesetDriver>();
        using var reopened = await SignIn("owner");
        using var reopenedRead = await ruleset.GetBuild(reopened, id);
        reopenedRead.StatusCode.Should().Be(HttpStatusCode.OK, await reopenedRead.Content.ReadAsStringAsync(testContext.CancellationToken));
        using var reopenedJson = JsonDocument.Parse(await reopenedRead.Content.ReadAsStringAsync(testContext.CancellationToken));
        reopenedJson.RootElement.GetProperty("build").GetProperty("sheetReady").GetBoolean().Should().BeTrue();
        reopenedJson.RootElement.GetProperty("build").GetProperty("sheet").GetProperty("statistics").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == "hit-points")
            .GetProperty("value").GetInt32().Should().Be(184);
        reopenedJson.RootElement.GetProperty("build").GetProperty("sheet").GetProperty("attacks")[0]
            .GetProperty("toHit").GetInt32().Should().Be(12);
        (await ReadStored(id)).Should().Be(complete);
        using (var lower = await ruleset.Advance(reopened, id,
                   new FighterAdvancementEditRequest(complete.Revision, pin, Guid.NewGuid(), entry, 2, [])))
        {
            lower.StatusCode.Should().Be(HttpStatusCode.OK, await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("sheetReady").GetBoolean().Should().BeFalse();
            json.RootElement.GetProperty("build").GetProperty("sheet").ValueKind.Should().Be(JsonValueKind.Null);
        }

        var reduced = await ReadStored(id);
        using var restored = await ruleset.Advance(reopened, id,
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
            using (var step = await ruleset.Advance(reopened, id,
                       new FighterAdvancementEditRequest(before.Revision, pin, Guid.NewGuid(), entry, level, [])))
            {
                step.StatusCode.Should().Be(HttpStatusCode.OK, await step.Content.ReadAsStringAsync(testContext.CancellationToken));
            }

            var current = (await characters.GetBuild(reopened, id))!;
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
        using (var restoreTwenty = await ruleset.Advance(reopened, id,
                   new FighterAdvancementEditRequest(atOne.Revision, pin, Guid.NewGuid(), entry, 20, [])))
        {
            restoreTwenty.StatusCode.Should().Be(HttpStatusCode.OK, await restoreTwenty.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var afterTwenty = (await characters.GetBuild(reopened, id))!;
        var restoredMastery = afterTwenty.Selections.Single(item => MatchesMasterySelection(item.Id, "/masteries"));
        afterTwenty = await Action(reopened, id, "choices", new RecordCharacterChoiceRequest(
            afterTwenty.Revision, Guid.NewGuid(), restoredMastery.Id, masteries));
        afterTwenty.SheetReady.Should().BeTrue();
        afterTwenty.Sheet!.Statistics.Single(item => item.Id == "hit-points").Value.Should().Be(184);
        afterTwenty.Sheet.Attacks.Single().ToHit.Should().Be(12);
        var restoredState = await ReadStored(id);
        using var clear = await ruleset.ClearWieldIntent(reopened, id,
            new FighterClearWieldEditRequest(restoredState.Revision, pin, Guid.NewGuid(), bow.Id));
        clear.StatusCode.Should().Be(HttpStatusCode.OK, await clear.Content.ReadAsStringAsync(testContext.CancellationToken));
        using var clearedJson = JsonDocument.Parse(await clear.Content.ReadAsStringAsync(testContext.CancellationToken));
        clearedJson.RootElement.GetProperty("build").GetProperty("sheetReady").GetBoolean().Should().BeFalse();
        clearedJson.RootElement.GetProperty("build").GetProperty("sheet").ValueKind.Should().Be(JsonValueKind.Null);
        (await ReadStored(id)).Sheet.Should().BeNull();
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
        return _host.Services.GetRequiredService<BrowserRequestHandler>().PostJson(browser, path, body);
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

    private sealed class TimingScope(TestContext context, string phase) : IDisposable
    {
        private readonly long _started = Stopwatch.GetTimestamp();

        public void Dispose()
        {
            context.WriteLine(FormattableString.Invariant(
                $"[TIMING] phase={phase} duration_ms={Stopwatch.GetElapsedTime(_started).TotalMilliseconds:F3}"));
        }
    }

    private sealed class CharacterCreationDriver : IDriver
    {
        private readonly BrowserRequestHandler _writes;
        private readonly TestContext _testContext;

        public CharacterCreationDriver(BrowserRequestHandler writes, TestContext testContext)
        {
            _writes = writes;
            _testContext = testContext;
        }

        public Task<HttpResponseMessage> Create(HttpClient browser, CreateCharacterRequest request)
        {
            return _writes.PostJson(browser, "/api/characters", request);
        }

        public Task<CharacterBuildResponse?> GetBuild(HttpClient browser, Guid characterId)
        {
            return browser.GetFromJsonAsync<CharacterBuildResponse>(
                $"/api/characters/{characterId}/build", _testContext.CancellationToken);
        }
    }

    private sealed class RulesetDriver : IDriver
    {
        private readonly BrowserRequestHandler _writes;
        private readonly TestContext _testContext;

        public RulesetDriver(BrowserRequestHandler writes, TestContext testContext)
        {
            _writes = writes;
            _testContext = testContext;
        }

        public Task<CharacterBuildResponse> RegisterClass(HttpClient browser, Guid characterId, CharacterBuildResponse state, string classId)
        {
            return Choose(browser, characterId, state, "/class", classId);
        }

        public Task<CharacterBuildResponse> ChooseSpecies(HttpClient browser, Guid characterId, CharacterBuildResponse state, string speciesId)
        {
            return Choose(browser, characterId, state, "/species", speciesId);
        }

        public Task<CharacterBuildResponse> ChooseBackground(HttpClient browser, Guid characterId, CharacterBuildResponse state, string backgroundId)
        {
            return Choose(browser, characterId, state, "/background", backgroundId);
        }

        public Task<CharacterBuildResponse> ChooseSize(HttpClient browser, Guid characterId, CharacterBuildResponse state, string sizeId)
        {
            return Choose(browser, characterId, state, "/size", sizeId);
        }

        public Task<CharacterBuildResponse> ChooseAbilityIncreases(HttpClient browser, Guid characterId, CharacterBuildResponse state, params string[] answers)
        {
            return Choose(browser, characterId, state, "/ability-increases", answers);
        }

        public Task<CharacterBuildResponse> ChooseSkills(HttpClient browser, Guid characterId, CharacterBuildResponse state, params string[] answers)
        {
            return Choose(browser, characterId, state, "/skills", answers);
        }

        public Task<CharacterBuildResponse> ChooseSkillful(HttpClient browser, Guid characterId, CharacterBuildResponse state, params string[] answers)
        {
            return Choose(browser, characterId, state, "/skillful", answers);
        }

        public Task<CharacterBuildResponse> ChooseGamingSet(HttpClient browser, Guid characterId, CharacterBuildResponse state, params string[] answers)
        {
            return Choose(browser, characterId, state, "/gaming-set", answers);
        }

        public Task<CharacterBuildResponse> ChooseVersatile(HttpClient browser, Guid characterId, CharacterBuildResponse state, params string[] answers)
        {
            return Choose(browser, characterId, state, "/versatile", answers);
        }

        public Task<CharacterBuildResponse> ChooseFightingStyle(HttpClient browser, Guid characterId, CharacterBuildResponse state, params string[] answers)
        {
            return Choose(browser, characterId, state, "/fighting-style", answers);
        }

        public Task<CharacterBuildResponse> ChooseMasteries(HttpClient browser, Guid characterId, CharacterBuildResponse state, params string[] answers)
        {
            return Choose(browser, characterId, state, "/masteries", answers);
        }

        public Task<CharacterBuildResponse> ChooseLanguages(HttpClient browser, Guid characterId, CharacterBuildResponse state, params string[] answers)
        {
            return Choose(browser, characterId, state, "/languages", answers);
        }

        public Task<HttpResponseMessage> Advance(HttpClient browser, Guid characterId, FighterAdvancementEditRequest request)
        {
            return _writes.PostJson(browser, $"/api/characters/{characterId}/advancement", request);
        }

        public Task<HttpResponseMessage> IncreaseAbilities(HttpClient browser, Guid characterId, FighterAbilityIncreaseEditRequest request)
        {
            return _writes.PostJson(browser, $"/api/characters/{characterId}/advancement/ability-increases", request);
        }

        public Task<HttpResponseMessage> Wield(HttpClient browser, Guid characterId, FighterWieldEditRequest request)
        {
            return _writes.PostJson(browser, $"/api/characters/{characterId}/advancement/wield", request);
        }

        public Task<HttpResponseMessage> ClearWieldIntent(HttpClient browser, Guid characterId, FighterClearWieldEditRequest request)
        {
            return _writes.PostJson(browser, $"/api/characters/{characterId}/advancement/wield/clear-intent", request);
        }

        public Task<HttpResponseMessage> GetBuild(HttpClient browser, Guid characterId)
        {
            return browser.GetAsync($"/api/characters/{characterId}/advancement/build", _testContext.CancellationToken);
        }

        private async Task<CharacterBuildResponse> Choose(HttpClient browser, Guid characterId, CharacterBuildResponse state,
            string suffix, params string[] answers)
        {
            var selection = state.Selections.Single(item => MatchesMasterySelection(item.Id, suffix));
            using var response = await _writes.PostJson(browser, $"/api/characters/{characterId}/choices",
                new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), selection.Id, answers));
            response.StatusCode.Should().Be(HttpStatusCode.OK,
                await response.Content.ReadAsStringAsync(_testContext.CancellationToken));
            return (await response.Content.ReadFromJsonAsync<CharacterBuildResponse>(_testContext.CancellationToken))!;
        }
    }
}

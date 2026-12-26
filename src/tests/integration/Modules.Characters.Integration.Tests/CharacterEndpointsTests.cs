using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Modules.Characters.Integration.Tests;
using Starlights.Integration;
using Starlights.Integration.Extensions;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Appearances;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Domain.Classes;
using Starlights.Modules.Characters.Domain.Progression;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;
using Starlights.Modules.Characters.Endpoints.Characters.GetCharacterDetails;
using Starlights.Modules.Characters.Endpoints.Characters.GetCharacters;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Identity.Features.Antiforgery;
using Starlights.Modules.Identity.Features.SignIn;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.Modules.Characters.Integration.Tests;

[TestClass]
public sealed class CharacterEndpointsTests(TestContext testContext)
{
    private const string _password = "Character-fixture-only-42!";
    private string _directory = null!;
    private IntegrationHost _host = null!;
    private Guid _ownerId;

    [TestInitialize]
    public async Task Initialize()
    {
        _directory = CharacterTestStorage.CreateDirectory("CharacterEndpoints");
        _host = (await new IntegrationHostBuilder().WithStarlightsApplication()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var scope = _host.Services.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountAdministration>();
        _ownerId = await accounts.CreateAsync("owner", _password, testContext.CancellationToken);
        await accounts.CreateAsync("other", _password, testContext.CancellationToken);
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        await _host.DisposeAsync();
        Directory.Delete(_directory, recursive: true);
    }

    [TestMethod]
    public async Task CreateListReopenAndRestart_PreserveIdentityAndExactContent_WithRealCookies()
    {
        using var browser = await SignIn("owner");
        var first = await Create(browser, ReferenceContent("Mira", "dnd5e5"));
        var second = await Create(browser, ReferenceContent("Mira"));
        first.Should().NotBe(second);
        var details = await browser.GetFromJsonAsync<GetCharacterDetailsResponse>($"/api/characters/{first}", testContext.CancellationToken);
        details!.Character.Name.Should().Be("Mira");
        details.Character.RulesetId.Should().Be("DND5E5");
        details.Character.Status.Should().Be("incomplete");
        details.Character.Level.Should().BeNull();
        details.Character.Content.Should().Be(new CharacterContentResponse("srd-5.2.1", "0.2.0", "srd521:character:default"));
        var list = await browser.GetFromJsonAsync<GetCharactersResponse>("/api/characters", testContext.CancellationToken);
        list!.Characters.Select(character => character.CharacterId).Should().BeEquivalentTo([first, second]);

        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder().WithStarlightsApplication()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        var restored = await reopened.GetFromJsonAsync<GetCharacterDetailsResponse>($"/api/characters/{first}", testContext.CancellationToken);
        restored!.Character.Should().BeEquivalentTo(details.Character);
    }

    [TestMethod]
    public async Task ProductionRuleset_CreateEditRestartAndEdit_PreservesExactPack()
    {
        // arrange
        var binding = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var catalog = _host.Services.GetRequiredService<CharacterContentCatalog>();
        var digest = catalog.GetContentPackDocument(binding).RawPackSha256;
        var interpreter = _host.Services.GetRequiredService<IRulesetContentInterpreter<ContentPack>>();
        _host.Services.GetServices<IRulesetContentRegistration>().Single(item => item.RulesetId == "DND5E5")
            .Should().BeSameAs(interpreter);
        using var browser = await SignIn("owner");

        // act - create and edit
        var id = await Create(browser, ReferenceContent("Pinned journey"));
        var initial = await Build(browser, id);
        var species = initial.Selections.Single(item => item.Id.EndsWith("/species", StringComparison.Ordinal));
        var edited = await Action(browser, id, "choices", new RecordCharacterChoiceRequest(
            initial.Revision, Guid.NewGuid(), species.Id, ["srd521:species:human"]));

        // act - restart and edit again
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder().WithStarlightsApplication()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        var restored = await Build(reopened, id);
        var size = restored.Selections.Single(item => item.Id.EndsWith("/size", StringComparison.Ordinal));
        var further = await Action(reopened, id, "choices", new RecordCharacterChoiceRequest(
            restored.Revision, Guid.NewGuid(), size.Id, ["srd521:size:medium"]));

        // assert
        restored.Should().BeEquivalentTo(edited, options => options.Excluding(snapshot => snapshot.AcceptedRevision));
        further.Revision.Should().BeGreaterThan(restored.Revision);
        further.Content.Should().Be(new CharacterBuildContentResponse(binding.PackId, binding.PackVersion, binding.CharacterElementId));
        _host.Services.GetRequiredService<CharacterContentCatalog>().GetContentPackDocument(binding).RawPackSha256
            .Should().Be(digest);
    }

    [TestMethod]
    [DataRow(null, "The Nameless One")]
    [DataRow("", "The Nameless One")]
    [DataRow("  ", "The Nameless One")]
    [DataRow("boundary", "boundary")]
    public async Task Names_HavePlaceholderAndAcceptTheMaximum(string? name, string expected)
    {
        using var browser = await SignIn("owner");
        if (name == "boundary")
        {
            name = expected = new string('x', 100);
        }

        var id = await Create(browser, ReferenceContent(name));
        var details = await browser.GetFromJsonAsync<GetCharacterDetailsResponse>($"/api/characters/{id}", testContext.CancellationToken);
        details!.Character.Name.Should().Be(expected);
    }

    [TestMethod]
    public async Task InvalidSelectionsAndOverlongNames_DoNotCreateCharacters()
    {
        using var browser = await SignIn("owner");
        CreateCharacterRequest[] invalid =
        [
            new() { Name = new string('x', 101), RulesetId = "DND5E5" },
            new() { Name = "Mira", RulesetId = "TEST" },
            new() { Name = "Mira", RulesetId = "unknown" },
            new() { Name = "Mira" },
            new() { Name = "Mira", RulesetId = "DND5E5", PackVersion = "latest" },
            new() { Name = "Mira", RulesetId = "DND5E5", PortraitUrl = "https://example.invalid/portrait" },
            new() { Name = "Legacy", CharacterCreationOptionId = Guid.NewGuid() },
            new() { Name = "Legacy", CharacterCreationOptionId = Guid.NewGuid(), RulesetId = "DND5E5" }
        ];
        foreach (var request in invalid)
        {
            using var response = await Write(browser, "/api/characters", request);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        var list = await browser.GetFromJsonAsync<GetCharactersResponse>("/api/characters", testContext.CancellationToken);
        list!.Characters.Should().BeEmpty();
        _host.Services.GetRequiredService<CharacterRulesets>().Contains("TEST").Should().BeFalse();
    }

    [TestMethod]
    public async Task Create_WithMultipleContentOptions_RequiresAnExactSelection()
    {
        using var browser = await SignIn("owner");
        using var response = await Write(browser, "/api/characters", new CreateCharacterRequest
        {
            Name = "Mira",
            RulesetId = "DND5E5"
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var list = await browser.GetFromJsonAsync<GetCharactersResponse>("/api/characters", testContext.CancellationToken);
        list!.Characters.Should().BeEmpty();
    }

    [TestMethod]
    [DataRow("duplicate-typed-service")]
    [DataRow("missing-typed-service")]
    [DataRow("duplicate-content-identity")]
    [DataRow("case-ambiguous-content-identity")]
    [DataRow("mismatched-typed-instance")]
    [DataRow("mismatched-character-identity")]
    [DataRow("duplicate-pair")]
    public async Task Startup_RejectsMissingOrAmbiguousTypedContentRegistration(string failure)
    {
        var builder = (await new IntegrationHostBuilder().WithStarlightsApplication()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(services =>
        {
            switch (failure)
            {
                case "duplicate-typed-service":
                    services.AddSingleton<IRulesetContentInterpreter<ContentPack>>(new ContentPackInterpreter());
                    break;
                case "missing-typed-service":
                    services.RemoveAll<IRulesetContentInterpreter<ContentPack>>();
                    break;
                case "duplicate-content-identity":
                    services.AddSingleton<IRulesetContentRegistration>(new ContentIdentity("DND5E5"));
                    break;
                case "case-ambiguous-content-identity":
                    services.AddSingleton<IRulesetContentRegistration>(new ContentIdentity("dnd5e5"));
                    break;
                case "mismatched-typed-instance":
                    services.RemoveAll<IRulesetContentRegistration>();
                    services.AddSingleton<IRulesetContentRegistration>(new ContentPackInterpreter());
                    break;
                case "mismatched-character-identity":
                    services.RemoveAll<ICharacterRuleset>();
                    services.AddSingleton<ICharacterRuleset, Starlights.RuleSets.TEST.TestRuleset>();
                    break;
                case "duplicate-pair":
                    services.AddSingleton<CharacterContentRegistration, CharacterContentRegistration<ContentPack>>();
                    break;
            }
        });

        Action resolveCatalog = () =>
        {
            using var invalidHost = builder.Build();
            invalidHost.Services.GetRequiredService<CharacterContentCatalog>();
        };

        resolveCatalog.Should().Throw<InvalidOperationException>();
    }

    private sealed record ContentIdentity(string RulesetId) : IRulesetContentRegistration;

    [TestMethod]
    public async Task Startup_RejectsAnIdentityAndPreconstructedPairWithoutTheHostTypedService()
    {
        var interpreter = new ContentPackInterpreter();
        var contentRulesets = new RulesetContentRegistry([interpreter]);
        var characterRulesets = new CharacterRulesets([new Starlights.RuleSets.DND5E5.Rules.Ruleset()]);
        var pair = new CharacterContentRegistration<ContentPack>([interpreter], contentRulesets, characterRulesets);
        var builder = (await new IntegrationHostBuilder().WithStarlightsApplication()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(services =>
        {
            services.RemoveAll<IRulesetContentInterpreter<ContentPack>>();
            services.RemoveAll<IRulesetContentRegistration>();
            services.AddSingleton<IRulesetContentRegistration>(interpreter);
            services.RemoveAll<CharacterContentRegistration>();
            services.AddSingleton<CharacterContentRegistration>(pair);
        });

        Action startHost = () =>
        {
            using var invalidHost = builder.Build();
        };

        startHost.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public async Task OwnershipAuthenticationAntiforgeryAndLegacyGuards_AreEnforced()
    {
        using var anonymous = _host.CreateBrowserClient();
        using var unauthorized = await anonymous.GetAsync("/api/characters", testContext.CancellationToken);
        unauthorized.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        unauthorized.Headers.Location.Should().BeNull();
        using var owner = await SignIn("owner");
        using var missingToken = await owner.PostAsJsonAsync("/api/characters",
            new CreateCharacterRequest { Name = "Mira", RulesetId = "DND5E5" }, testContext.CancellationToken);
        missingToken.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var id = await Create(owner, ReferenceContent("Mira"));
        using var other = await SignIn("other");
        var list = await other.GetFromJsonAsync<GetCharactersResponse>("/api/characters", testContext.CancellationToken);
        list!.Characters.Should().BeEmpty();
        using var hidden = await other.GetAsync($"/api/characters/{id}", testContext.CancellationToken);
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var unknown = await owner.GetAsync($"/api/characters/{Guid.NewGuid()}", testContext.CancellationToken);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var legacyRead = await owner.GetAsync($"/api/characters/{id}/ability-scores", testContext.CancellationToken);
        legacyRead.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
    }

    [TestMethod]
    [DataRow("missing-state")]
    [DataRow("missing-content")]
    [DataRow("missing-ruleset")]
    public async Task Reopen_UnavailableSavedStateFailsWithoutRepair(string failure)
    {
        using var browser = await SignIn("owner");
        var id = await Create(browser, ReferenceContent("Private Character"));
        var factory = _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>();
        await using (var context = await factory.CreateDbContextAsync(testContext.CancellationToken))
        {
            var state = await context.Set<CharacterBuildRecord>().SingleAsync(testContext.CancellationToken);
            if (failure == "missing-state")
            {
                context.Remove(state);
            }
            else if (failure == "missing-content")
            {
                state.PackVersion = "9.9.9";
            }
            else
            {
                var root = await context.Set<Character>().SingleAsync(testContext.CancellationToken);
                context.Entry(root).Property(character => character.RulesetId).CurrentValue = "MISSING";
            }
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        using var response = await browser.GetAsync($"/api/characters/{id}", testContext.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<CharacterConflictProblem>(testContext.CancellationToken);
        problem.Should().NotBeNull();
        problem!.Code.Should().Be(failure switch
        {
            "missing-content" => "character.content-unavailable",
            "missing-ruleset" => "character.build-unsupported",
            _ => "character.saved-state-invalid"
        });
        (await response.Content.ReadAsStringAsync(testContext.CancellationToken)).Should().NotContain("Private Character");
        await using var unchanged = await factory.CreateDbContextAsync(testContext.CancellationToken);
        var persisted = await unchanged.Set<Character>().SingleAsync(testContext.CancellationToken);
        persisted.Name.Should().Be("Private Character");
        persisted.RulesetId.Should().Be(failure == "missing-ruleset" ? "MISSING" : "DND5E5");
        var stored = await unchanged.Set<CharacterBuildRecord>().SingleOrDefaultAsync(testContext.CancellationToken);
        if (failure == "missing-state")
        {
            stored.Should().BeNull();
        }
        else
        {
            stored!.PackVersion.Should().Be(failure == "missing-content" ? "9.9.9" : "0.2.0");
        }
    }

    [TestMethod]
    public async Task Collection_PagesWithoutDuplicates_AndRejectsInvalidOffsets()
    {
        using var browser = await SignIn("owner");
        var created = new List<Guid>();
        for (var index = 0; index < 51; index++)
        {
            created.Add(await Create(browser, ReferenceContent("Mira")));
        }

        var first = await browser.GetFromJsonAsync<GetCharactersResponse>("/api/characters", testContext.CancellationToken);
        first!.Characters.Should().HaveCount(50);
        first.NextOffset.Should().Be(50);
        var second = await browser.GetFromJsonAsync<GetCharactersResponse>("/api/characters?offset=50", testContext.CancellationToken);
        second!.Characters.Should().ContainSingle();
        second.NextOffset.Should().BeNull();
        first.Characters.Concat(second.Characters).Select(character => character.CharacterId)
            .Should().OnlyHaveUniqueItems().And.BeEquivalentTo(created);
        var repeated = await browser.GetFromJsonAsync<GetCharactersResponse>("/api/characters", testContext.CancellationToken);
        repeated!.Characters.Select(character => character.CharacterId)
            .Should().Equal(first.Characters.Select(character => character.CharacterId));
        foreach (var offset in new[] { "-1", "2147483647", "invalid" })
        {
            using var invalid = await browser.GetAsync($"/api/characters?offset={offset}", testContext.CancellationToken);
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
    }

    [TestMethod]
    public async Task Endpoints_AreRegisteredOnce_AndOptionsComeFromBundledContent()
    {
        using var browser = await SignIn("owner");
        var options = await browser.GetFromJsonAsync<RulesetOptionResponse[]>("/api/characters/rulesets", testContext.CancellationToken);
        options.Should().HaveCount(3);
        options.Should().ContainSingle(option => option.Content.PackId == "srd-5.2.1")
            .Which.Content.PackVersion.Should().Be("0.2.0");
        options.Should().ContainSingle(option => option.Content.PackId == "srd-5.2.1-fighter-authored")
            .Which.Content.PackVersion.Should().Be("1.9.0");
        options.Should().ContainSingle(option => option.Content.PackId == "srd521")
            .Which.Content.Should().Be(new CharacterContentResponse("srd521", "3.0.0", "srd521:character:adventurer"));
        var routes = _host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .SelectMany(endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods
                .Select(method => $"{method} {endpoint.RoutePattern.RawText}") ?? [])
            .Where(route => route.Contains("/api/characters", StringComparison.Ordinal)
                || route.Contains("/api/identity", StringComparison.Ordinal)
                || route.Contains("/api/files", StringComparison.Ordinal));
        routes.Should().OnlyHaveUniqueItems();
    }

    [TestMethod]
    public async Task Create_PinsTheSrd521CatalogAdventurer()
    {
        using var browser = await SignIn("owner");
        var id = await Create(browser, new()
        {
            Name = "Adventurer",
            RulesetId = "DND5E5",
            PackId = "srd521",
            PackVersion = "3.0.0",
            CharacterElementId = "srd521:character:adventurer"
        });
        var details = await browser.GetFromJsonAsync<GetCharacterDetailsResponse>(
            $"/api/characters/{id}", testContext.CancellationToken);
        details!.Character.Content.Should().Be(new CharacterContentResponse("srd521", "3.0.0", "srd521:character:adventurer"));
        details.Character.RulesetId.Should().Be("DND5E5");
    }

    [TestMethod]
    public async Task ExplicitTestHost_CreatesAndReopensSyntheticStateThroughTheSameApi()
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder().WithStarlightsApplication()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, testRuleset: true))
            .Build();
        var browser = await SignIn("owner");
        var id = await Create(browser, new() { RulesetId = "test", Name = "Synthetic" });
        var details = await browser.GetFromJsonAsync<GetCharacterDetailsResponse>(
            $"/api/characters/{id}", testContext.CancellationToken);
        details!.Character.Status.Should().Be("incomplete");
        details.Character.RulesetId.Should().Be("TEST");
        details.Character.Content.Should().Be(new CharacterContentResponse(
            "test-initialization", "0.1.0", "test:character:default"));
        details.Character.BuildSupported.Should().BeFalse();

        using var build = await browser.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        build.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var problem = await build.Content.ReadFromJsonAsync<CharacterConflictProblem>(testContext.CancellationToken);
        problem!.Code.Should().Be("character.build-unsupported");
        var other = await SignIn("other");
        using var hidden = await other.GetAsync($"/api/characters/{id}", testContext.CancellationToken);
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);

        async Task<string> StoredComposition()
        {
            var contexts = _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>();
            await using var context = await contexts.CreateDbContextAsync(testContext.CancellationToken);
            return (await context.Set<CharacterBuildRecord>().SingleAsync(
                record => record.CharacterId == new CharacterId(id), testContext.CancellationToken)).Composition;
        }

        var storedComposition = await StoredComposition();
        using (var json = JsonDocument.Parse(storedComposition))
        {
            json.RootElement.GetProperty("Marker").GetString().Should().Be("initialized-by-test");
        }

        browser.Dispose();
        other.Dispose();
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder().WithStarlightsApplication()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, testRuleset: true))
            .Build();
        using var reopened = await SignIn("owner");
        using var reopenedDetails = await reopened.GetAsync($"/api/characters/{id}", testContext.CancellationToken);
        reopenedDetails.StatusCode.Should().Be(HttpStatusCode.OK);
        var reopenedCharacter = await reopenedDetails.Content.ReadFromJsonAsync<GetCharacterDetailsResponse>(
            testContext.CancellationToken);
        reopenedCharacter!.Character.RulesetId.Should().Be("TEST");
        reopenedCharacter.Character.Content.Should().Be(new CharacterContentResponse(
            "test-initialization", "0.1.0", "test:character:default"));
        reopenedCharacter.Character.BuildSupported.Should().BeFalse();
        using var reopenedBuild = await reopened.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        reopenedBuild.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var reopenedOther = await SignIn("other");
        using var reopenedHidden = await reopenedOther.GetAsync($"/api/characters/{id}", testContext.CancellationToken);
        reopenedHidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await StoredComposition()).Should().Be(storedComposition);
    }

    [TestMethod]
    public async Task LegacyCharacterDetails_RemainAvailableOnlyToTheirOwner()
    {
        var legacy = await PersistLegacyCharacter("Legacy Character");

        using var owner = await SignIn("owner");
        using var response = await owner.GetAsync($"/api/characters/{legacy.Id.Value}", testContext.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var details = await response.Content.ReadFromJsonAsync<GetCharacterDetailsResponse>(testContext.CancellationToken);
        details!.Character.CharacterId.Should().Be(legacy.Id.Value);
        details.Character.Name.Should().Be("Legacy Character");
        details.Character.RulesetId.Should().BeNull();
        details.Character.Status.Should().Be("legacy");
        details.Character.BuildSupported.Should().BeFalse();

        using var other = await SignIn("other");
        using var hidden = await other.GetAsync($"/api/characters/{legacy.Id.Value}", testContext.CancellationToken);
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [TestMethod]
    [DataRow("whitespace")]
    [DataRow("over-limit")]
    [DataRow("non-text")]
    public async Task InvalidLegacyRootName_IsSafeForOwnerReadsAndEditsAndHiddenFromOthers(string invalidState)
    {
        const string originalName = "Legacy private name";
        var legacy = await PersistLegacyCharacter(originalName);
        await CorruptLegacyName(legacy.Id.Value, invalidState);
        var before = await CaptureLegacyState(legacy.Id.Value);

        using var owner = await SignIn("owner");
        using var details = await owner.GetAsync($"/api/characters/{legacy.Id.Value}", testContext.CancellationToken);
        await AssertSavedStateConflict(details, originalName);
        (await CaptureLegacyState(legacy.Id.Value)).Should().Be(before);

        using var build = await owner.GetAsync($"/api/characters/{legacy.Id.Value}/build", testContext.CancellationToken);
        await AssertSavedStateConflict(build, originalName);
        (await CaptureLegacyState(legacy.Id.Value)).Should().Be(before);

        var replay = new SaveCharacterDetailsRequest(0, Guid.NewGuid(), "must not be saved", null, null, null);
        using var firstDetailsEdit = await Write(owner, $"/api/characters/{legacy.Id.Value}/details", replay);
        await AssertSavedStateConflict(firstDetailsEdit, originalName);
        (await CaptureLegacyState(legacy.Id.Value)).Should().Be(before);
        using var replayedDetailsEdit = await Write(owner, $"/api/characters/{legacy.Id.Value}/details", replay);
        await AssertSavedStateConflict(replayedDetailsEdit, originalName);
        (await CaptureLegacyState(legacy.Id.Value)).Should().Be(before);

        using var navigationEdit = await Write(owner, $"/api/characters/{legacy.Id.Value}/navigation",
            new SaveCharacterNavigationRequest(0, Guid.NewGuid(), "origin"));
        await AssertSavedStateConflict(navigationEdit, originalName);
        (await CaptureLegacyState(legacy.Id.Value)).Should().Be(before);

        using var other = await SignIn("other");
        using var hiddenDetails = await other.GetAsync($"/api/characters/{legacy.Id.Value}", testContext.CancellationToken);
        hiddenDetails.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var hiddenBuild = await other.GetAsync($"/api/characters/{legacy.Id.Value}/build", testContext.CancellationToken);
        hiddenBuild.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var hiddenReplay = await Write(other, $"/api/characters/{legacy.Id.Value}/details", replay);
        hiddenReplay.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var hiddenNavigation = await Write(other, $"/api/characters/{legacy.Id.Value}/navigation",
            new SaveCharacterNavigationRequest(0, Guid.NewGuid(), "origin"));
        hiddenNavigation.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var hiddenDetailsEdit = await Write(other, $"/api/characters/{legacy.Id.Value}/details",
            new SaveCharacterDetailsRequest(0, Guid.NewGuid(), "hidden", null, null, null));
        hiddenDetailsEdit.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CaptureLegacyState(legacy.Id.Value)).Should().Be(before);
    }

    [TestMethod]
    public void NullOwnerScopedRootName_IsClassifiedAsSavedStateInvalid()
    {
        Action read = () => CharacterReconstitution.ReadNameValue(null);

        read.Should().Throw<InvalidCharacterStateException>();
    }

    [TestMethod]
    public async Task OpenApi_ContainsModernAndRetainedCharacterContracts()
    {
        using var browser = _host.CreateBrowserClient();
        var json = await browser.GetStringAsync("/openapi/v1.json", testContext.CancellationToken);
        using var document = JsonDocument.Parse(json);
        var paths = document.RootElement.GetProperty("paths");
        paths.GetProperty("/api/characters").GetProperty("post").GetProperty("responses").GetProperty("201")
            .ValueKind.Should().Be(JsonValueKind.Object);
        paths.TryGetProperty("/api/characters/rulesets", out _).Should().BeTrue();
        paths.GetProperty("/api/characters/{characterId}").TryGetProperty("delete", out _).Should().BeFalse();
        paths.TryGetProperty("/api/characters/{characterId}/classes", out _).Should().BeFalse();
        if (Environment.GetEnvironmentVariable("STARLIGHTS_OPENAPI_OUTPUT") is { Length: > 0 } output)
        {
            await File.WriteAllTextAsync(output, json, testContext.CancellationToken);
        }
    }

    private async Task<HttpClient> SignIn(string username)
    {
        var browser = _host.CreateBrowserClient();
        using var response = await Write(browser, "/api/identity/sign-in", new SignInRequest { Username = username, Password = _password });
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        return browser;
    }

    [TestMethod]
    public async Task ReferenceJourney_ClaimsIndependentlyAndPersistsAnIndependentlyVerifiedSheet()
    {
        using var browser = await SignIn("owner");
        var id = await Create(browser, ReferenceContent("Reference"));
        var state = await Build(browser, id);
        state.BuildComplete.Should().BeFalse();
        state.SheetReady.Should().BeTrue();
        state.Abilities.Select(ability => ability.Input).Should().Equal(15, 14, 13, 12, 10, 8);
        state.Abilities.Should().OnlyContain(ability => !ability.IsFallback && ability.Issue == null);
        async Task Choose(string suffix, params string[] answers)
        {
            var selection = state.Selections.Single(selection => selection.Id.EndsWith(suffix, StringComparison.Ordinal));
            state = await Action(browser, id, "choices", new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), selection.Id, answers));
        }
        await Choose("/class", "srd521:class:fighter");
        await Choose("/species", "srd521:species:human");
        await Choose("/background", "srd521:background:soldier");
        await Choose("/size", "srd521:size:medium");
        state = await Action(browser, id, "ability-scores", new AssignCharacterAbilitiesRequest(state.Revision, Guid.NewGuid(),
            new() { ["strength"] = 15, ["dexterity"] = 14, ["constitution"] = 13, ["intelligence"] = 8, ["wisdom"] = 10, ["charisma"] = 12 }));
        await Choose("/ability-increases", "srd521:soldier-increases:str-con");
        await Choose("/skills", "srd521:skill:insight", "srd521:skill:survival");
        await Choose("/skillful", "srd521:skill:perception");
        await Choose("/gaming-set", "srd521:gaming-set:dice");
        await Choose("/versatile", "srd521:origin-feat:alert");
        await Choose("/fighting-style", "srd521:fighting-style:defense");
        await Choose("/masteries", "srd521:mastery:greatsword", "srd521:mastery:flail", "srd521:mastery:javelin");
        await Choose("/languages", "srd521:language:dwarvish", "srd521:language:elvish");
        var packages = state.Selections.Where(selection => selection.Id.EndsWith("/equipment", StringComparison.Ordinal)).ToArray();
        foreach (var selection in packages)
        {
            var option = selection.Options.Single(option => option.Id.EndsWith(":a", StringComparison.Ordinal));
            state = await Action(browser, id, "choices", new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), selection.Id, [option.Id]));
        }
        state.BuildComplete.Should().BeTrue();
        state.Content.Should().Be(new CharacterBuildContentResponse("srd-5.2.1", "0.2.0", "srd521:character:default"));
        state.OwnedItems.Should().BeEmpty();
        state.Sheet!.Gold.Should().Be(0);
        state.EquipmentClaims.Where(claim => packages.Any(package => package.Id == claim.SelectionId))
            .Should().OnlyContain(claim => !claim.Claimed);
        foreach (var package in packages)
        {
            state = await Action(browser, id, "equipment-claims", new ClaimCharacterEquipmentRequest(state.Revision, Guid.NewGuid(), package.Id));
        }

        state.EquipmentClaims.Where(claim => packages.Any(package => package.Id == claim.SelectionId))
            .Should().OnlyContain(claim => claim.Claimed);
        var armor = state.OwnedItems.Single(item => item.CanWear);
        var greatsword = state.OwnedItems.Single(item => item.Name == "Greatsword");
        state = await Action(browser, id, "equipment", new EquipCharacterRequest(state.Revision, Guid.NewGuid(), armor.Id, greatsword.Id));
        state.Abilities.Select(ability => ability.Score).Should().Equal(17, 14, 14, 8, 10, 12);
        var numbers = state.Sheet!.Statistics.ToDictionary(statistic => statistic.Id, statistic => statistic.Value);
        // Expected values are independently derived from the official SRD, not from this evaluator.
        foreach (var expected in new Dictionary<string, int>
        {
            ["proficiency-bonus"] = 2, ["hit-points"] = 12, ["speed"] = 30, ["armor-class"] = 17, ["initiative"] = 4,
            ["strength.save"] = 5, ["constitution.save"] = 4, ["athletics"] = 5, ["intimidation"] = 3, ["insight"] = 2,
            ["survival"] = 2, ["perception"] = 2, ["passive-perception"] = 12, ["second-wind-uses"] = 2
        })
        {
            numbers[expected.Key].Should().Be(expected.Value, expected.Key);
        }

        state.Sheet.Statistics.Should().OnlyContain(statistic => statistic.Sources.Count > 0);
        state.Sheet.Attacks.Should().ContainSingle().Which.Should().Be(new CharacterAttackResponse("Greatsword", 5, "2d6+3 slashing", "Graze"));
        state.Sheet!.Gold.Should().Be(18);
        var before = state;
        state = await Action(browser, id, "equipment-claims", new ClaimCharacterEquipmentRequest(state.Revision, Guid.NewGuid(), packages[0].Id));
        state.OwnedItems.Should().BeEquivalentTo(before.OwnedItems);
        state.Sheet!.Gold.Should().Be(18);
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder().WithStarlightsApplication()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        (await Build(reopened, id)).Should().BeEquivalentTo(state, options => options.Excluding(snapshot => snapshot.AcceptedRevision));

        var contexts = _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>();
        await using var context = await contexts.CreateDbContextAsync(testContext.CancellationToken);
        var persisted = await context.Set<CharacterBuildRecord>().AsNoTracking()
            .SingleAsync(record => record.CharacterId == new CharacterId(id), testContext.CancellationToken);
        persisted.PackId.Should().Be("srd-5.2.1");
        persisted.PackVersion.Should().Be("0.2.0");
        persisted.CharacterElementId.Should().Be("srd521:character:default");
        using (var payload = JsonDocument.Parse(persisted.Composition))
        {
            var facts = payload.RootElement.GetProperty("Facts");
            facts.TryGetProperty("Advancement", out _).Should().BeFalse();
            facts.TryGetProperty("WieldIntents", out _).Should().BeFalse();
            facts.GetProperty("Choices").EnumerateObject().Should().NotBeEmpty();
        }

        testContext.WriteLine(
            $"G04 persisted source binding: DND5E5 / {persisted.PackId} / {persisted.PackVersion} / {persisted.CharacterElementId}");
        testContext.WriteLine($"G04 persisted Character ID: {id:D}; revision: {persisted.Revision}");
        testContext.WriteLine(
            $"G04 composition UTF-8 SHA-256: {Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(persisted.Composition)))}");
        var evidenceDirectory = Environment.GetEnvironmentVariable("STARLIGHTS_G04_EVIDENCE_DIRECTORY");
        if (!string.IsNullOrWhiteSpace(evidenceDirectory))
        {
            Directory.CreateDirectory(evidenceDirectory);
            var payloadPath = Path.Combine(evidenceDirectory, "g04-source-composition.json");
            await File.WriteAllBytesAsync(payloadPath, Encoding.UTF8.GetBytes(persisted.Composition),
                testContext.CancellationToken);
            testContext.WriteLine($"G04 raw composition artifact: {payloadPath}");
        }
    }

    [TestMethod]
    public async Task Restart_WithNewerCatalogOption_PreservesOldExactPinBuildAndSheet()
    {
        using var browser = await SignIn("owner");
        var id = await Create(browser, ReferenceContent("Pinned"));
        var before = await Build(browser, id);
        var selection = before.Selections.Single(item => item.Id.EndsWith("/species", StringComparison.Ordinal));
        var chosen = await Action(browser, id, "choices", new RecordCharacterChoiceRequest(
            before.Revision, Guid.NewGuid(), selection.Id, ["srd521:species:human"]));

        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder().WithStarlightsApplication()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: services =>
        {
            services.RemoveAll<CharacterContentCatalog>();
            services.AddSingleton(provider =>
            {
                var registry = provider.GetRequiredService<RulesetContentRegistry>();
                var catalog = new CharacterContentCatalog(provider.GetRequiredService<ContentPackReader>(), registry,
                    provider.GetRequiredService<CharacterRulesets>(),
                    provider.GetServices<CharacterContentRegistration>(), provider);
                var assembly = typeof(ContentPackInterpreter).Assembly;
                catalog.AddEmbeddedPack(assembly, "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json");
                catalog.AddEmbeddedPack(assembly, "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json");
                catalog.AddEmbeddedPack(assembly, "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.9.0.json");
                using var stream = assembly.GetManifestResourceStream(
                    "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json")!;
                using var reader = new StreamReader(stream);
                var original = reader.ReadToEnd();
                var newer = original.Replace("\"version\": \"0.2.0\"", "\"version\": \"0.2.1\"",
                    StringComparison.Ordinal);
                newer.Should().NotBe(original);
                catalog.AddPack(newer);
                return catalog;
            });
        }))
            .Build();
        using var reopened = await SignIn("owner");
        var available = await reopened.GetFromJsonAsync<RulesetOptionResponse[]>(
            "/api/characters/rulesets", testContext.CancellationToken);
        available.Should().ContainSingle(option => option.Content.PackVersion == "0.2.1");
        var details = await reopened.GetFromJsonAsync<GetCharacterDetailsResponse>(
            $"/api/characters/{id}", testContext.CancellationToken);
        details!.Character.Content!.PackVersion.Should().Be("0.2.0");
        details.Character.BuildSupported.Should().BeTrue();
        var restored = await Build(reopened, id);
        restored.Should().BeEquivalentTo(chosen, options => options.Excluding(snapshot => snapshot.AcceptedRevision));
        restored.SheetReady.Should().BeTrue();
        restored.Sheet.Should().NotBeNull();
        var size = restored.Selections.Single(item => item.Id.EndsWith("/size", StringComparison.Ordinal));
        var edited = await Action(reopened, id, "choices", new RecordCharacterChoiceRequest(
            restored.Revision, Guid.NewGuid(), size.Id, ["srd521:size:medium"]));
        edited.Revision.Should().BeGreaterThan(restored.Revision);
    }

    [TestMethod]
    public async Task ReliableEdits_RejectStaleInvalidAndMismatchedRetries_AndPreserveOriginalAcceptance()
    {
        using var browser = await SignIn("owner");
        var id = await Create(browser, ReferenceContent());
        using var missingRevision = await Write(browser, $"/api/characters/{id}/name", new { OperationId = Guid.NewGuid(), Name = "Missing revision" });
        missingRevision.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var original = new NameCharacterRequest(0, Guid.NewGuid(), "First");
        var first = await Action(browser, id, "name", original);
        first.Revision.Should().Be(1);
        var contexts = _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>();
        await using (var context = await contexts.CreateDbContextAsync(testContext.CancellationToken))
        {
            var receipt = await context.Set<CharacterEditOperationRecord>().SingleAsync(
                record => record.OperationId == original.OperationId, testContext.CancellationToken);
            receipt.FingerprintVersion.Should().Be(2);
            receipt.OperationKind.Should().Be("character-build-edit:NameCharacterRequest");
            receipt.ExpectedRevision.Should().Be(0);
            receipt.LifecycleState.Should().Be(CharacterEditOperationLifecycle.Accepted);
            receipt.Revision.Should().Be(1);
            receipt.Status.Should().Be(CharacterEditOperationStatuses.Ready);
        }

        var second = await Action(browser, id, "name", new NameCharacterRequest(1, Guid.NewGuid(), "Second"));
        var replay = await Action(browser, id, "name", original);
        replay.Revision.Should().Be(2);
        replay.AcceptedRevision.Should().Be(1);
        replay.Name.Should().Be("Second");

        using (var crossRoute = await Write(browser, $"/api/characters/{id}/details",
            new SaveCharacterDetailsRequest(0, original.OperationId, "different route", null, null, null)))
        {
            crossRoute.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        using var stale = await Write(browser, $"/api/characters/{id}/name", new NameCharacterRequest(0, Guid.NewGuid(), "Stale"));
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var mismatch = await Write(browser, $"/api/characters/{id}/name", original with { Name = "Different payload" });
        mismatch.StatusCode.Should().Be(HttpStatusCode.Conflict);
        foreach (var input in new[]
        {
            new Dictionary<string,int> { ["strength"] = 15, ["dexterity"] = 15 },
            new Dictionary<string,int> { ["unknown"] = 14 },
            new Dictionary<string,int> { ["strength"] = 99 }
        })
        {
            using var invalid = await Write(browser, $"/api/characters/{id}/ability-scores", new AssignCharacterAbilitiesRequest(2, Guid.NewGuid(), input));
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
        (await Build(browser, id)).Should().BeEquivalentTo(second, options => options.Excluding(snapshot => snapshot.AcceptedRevision));
        var partial = await Action(browser, id, "ability-scores", new AssignCharacterAbilitiesRequest(2, Guid.NewGuid(), new() { ["strength"] = 15 }));
        partial.BuildComplete.Should().BeFalse();
        partial.Abilities.Single(ability => ability.Id == "strength").Input.Should().Be(15);
        using var other = await SignIn("other");
        using var hidden = await other.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var hiddenWrite = await Write(other, $"/api/characters/{id}/name", new NameCharacterRequest(3, Guid.NewGuid(), "Stolen"));
        hiddenWrite.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await using var receipts = await contexts.CreateDbContextAsync(testContext.CancellationToken);
        (await receipts.Set<CharacterEditOperationRecord>().CountAsync(testContext.CancellationToken)).Should().Be(3);
    }

    [TestMethod]
    public async Task LegacyReceipt_ReplaysOnlyItsExactHistoricalRouteAndTypeBeforeStaleRevision()
    {
        using var browser = await SignIn("owner");
        var id = await Create(browser, ReferenceContent());
        var original = new NameCharacterRequest(0, Guid.NewGuid(), "Legacy accepted");
        var first = await Action(browser, id, "name", original);
        first.Revision.Should().Be(1);

        var contexts = _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>();
        await using (var context = await contexts.CreateDbContextAsync(testContext.CancellationToken))
        {
            var receipt = await context.Set<CharacterEditOperationRecord>().SingleAsync(
                record => record.CharacterId == new CharacterId(id)
                    && record.OperationId == original.OperationId,
                testContext.CancellationToken);
            receipt.Fingerprint = LegacyRequestFingerprint(original);
            receipt.FingerprintVersion = 1;
            receipt.OperationOrigin = CharacterEditOperationOrigins.Unknown;
            receipt.OperationKind = null;
            receipt.ExpectedRevision = null;
            receipt.CapabilityPayload = null;
            receipt.CapabilityPayloadDigest = null;
            await context.SaveChangesAsync(testContext.CancellationToken);
        }

        var current = await Action(browser, id, "name",
            new NameCharacterRequest(1, Guid.NewGuid(), "Current"));
        current.Revision.Should().Be(2);
        var replay = await Action(browser, id, "name", original);
        replay.Revision.Should().Be(2);
        replay.AcceptedRevision.Should().Be(1);
        replay.Name.Should().Be("Current");

        using var crossRoute = await Write(browser, $"/api/characters/{id}/details",
            new SaveCharacterDetailsRequest(0, original.OperationId, "different route", null, null, null));
        crossRoute.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var altered = await Write(browser, $"/api/characters/{id}/name",
            original with { Name = "Not the historical request" });
        altered.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [TestMethod]
    public async Task LegacyReceipt_ReplaysExactHistoricalRouteAndTypeBeforeStaleRevision_OnSqlServer()
    {
        var connectionString = Environment.GetEnvironmentVariable("F05_US02_T03_SQL_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Assert.Inconclusive("Set F05_US02_T03_SQL_CONNECTION to run legacy replay on SQL Server.");
        }

        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder().WithStarlightsApplication()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken, sqlCharactersConnectionString: connectionString))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();

        using var browser = await SignIn("owner");
        var id = await Create(browser, ReferenceContent());
        var original = new NameCharacterRequest(0, Guid.NewGuid(), "Legacy accepted over SQL");
        var first = await Action(browser, id, "name", original);
        first.Revision.Should().Be(1);

        var contexts = _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>();
        await using (var context = await contexts.CreateDbContextAsync(testContext.CancellationToken))
        {
            var receipt = await context.Set<CharacterEditOperationRecord>().SingleAsync(
                record => record.CharacterId == new CharacterId(id)
                    && record.OperationId == original.OperationId,
                testContext.CancellationToken);
            receipt.Fingerprint = LegacyRequestFingerprint(original);
            receipt.FingerprintVersion = 1;
            receipt.OperationOrigin = CharacterEditOperationOrigins.Unknown;
            receipt.OperationKind = null;
            receipt.ExpectedRevision = null;
            receipt.CapabilityPayload = null;
            receipt.CapabilityPayloadDigest = null;
            await context.SaveChangesAsync(testContext.CancellationToken);
        }

        var current = await Action(browser, id, "name",
            new NameCharacterRequest(1, Guid.NewGuid(), "Current SQL revision"));
        current.Revision.Should().Be(2);
        browser.Dispose();
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder().WithStarlightsApplication()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken, sqlCharactersConnectionString: connectionString))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();

        using var restartedBrowser = await SignIn("owner");
        var replay = await Action(restartedBrowser, id, "name", original);
        replay.Revision.Should().Be(2);
        replay.AcceptedRevision.Should().Be(1);
        replay.Name.Should().Be("Current SQL revision");

        using var crossRoute = await Write(restartedBrowser, $"/api/characters/{id}/details",
            new SaveCharacterDetailsRequest(0, original.OperationId, "different route", null, null, null));
        crossRoute.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var altered = await Write(restartedBrowser, $"/api/characters/{id}/name",
            original with { Name = "Not the historical SQL request" });
        altered.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [TestMethod]
    public async Task ConcurrentEdits_CommitExactlyOneRevisionAndReceipt()
    {
        using var browser = await SignIn("owner");
        var id = await Create(browser, ReferenceContent());
        var results = await Task.WhenAll(Write(browser, $"/api/characters/{id}/name", new NameCharacterRequest(0, Guid.NewGuid(), "A")),
            Write(browser, $"/api/characters/{id}/name", new NameCharacterRequest(0, Guid.NewGuid(), "B")));
        try { results.Select(result => result.StatusCode).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.Conflict]); }
        finally { foreach (var result in results)
            {
                result.Dispose();
            }
        }
        var state = await Build(browser, id);
        state.Revision.Should().Be(1);
        await using var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>().CreateDbContextAsync(testContext.CancellationToken);
        (await context.Set<CharacterEditOperationRecord>().CountAsync(testContext.CancellationToken)).Should().Be(1);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task AcceptedWork_AfterRequestCancellation_PersistsOutcomeAndNeverShowsAnOldSheet(bool fail)
    {
        await _host.DisposeAsync();
        var controlled = new ControlledCharacterCalculation(fail);
        _host = (await new IntegrationHostBuilder().WithStarlightsApplication()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: services => services.AddSingleton<ICharacterSheetCalculation>(controlled)))
            .Build();
        using var browser = await SignIn("owner");
        var id = await Create(browser, ReferenceContent());
        using var cancellation = new CancellationTokenSource();
        var token = await browser.GetFromJsonAsync<AntiforgeryResponse>("/api/identity/antiforgery", testContext.CancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/characters/{id}/name")
        { Content = JsonContent.Create(new NameCharacterRequest(0, Guid.NewGuid(), "Accepted")) };
        request.Headers.Add(token!.HeaderName, token.RequestToken);
        var sending = browser.SendAsync(request, cancellation.Token);
        await controlled.Started.Task.WaitAsync(TimeSpan.FromSeconds(20), testContext.CancellationToken);
        var pending = await Build(browser, id);
        pending.Status.Should().Be("pending");
        pending.Name.Should().Be("Accepted");
        pending.Sheet.Should().BeNull();
        pending.SheetReady.Should().BeFalse();
        pending.Abilities.Select(ability => ability.BaseScore).Should().Equal(15, 14, 13, 12, 10, 8);
        pending.Abilities.Should().OnlyContain(ability => ability.Score == null && ability.Modifier == null && ability.OrdinaryScore == null);
        cancellation.Cancel();
        controlled.Release.TrySetResult();
        try { using var response = await sending; } catch (OperationCanceledException) { }
        CharacterBuildResponse result = pending;
        for (var attempt = 0; attempt < 100 && result.Status == "pending"; attempt++)
        {
            await Task.Delay(20, testContext.CancellationToken);
            result = await Build(browser, id);
        }
        result.Status.Should().Be(fail ? "failed" : "ready");
        result.Revision.Should().Be(1);
        result.Name.Should().Be("Accepted");
        if (fail)
        {
            result.Sheet.Should().BeNull();
            result.Failure.Should().NotContain("Private internal failure");
            result.Abilities.Select(ability => ability.BaseScore).Should().Equal(15, 14, 13, 12, 10, 8);
            result.Abilities.Should().OnlyContain(ability => ability.Score == null && ability.Modifier == null && ability.OrdinaryScore == null);
        }
    }

    [TestMethod]
    public async Task Restart_PreservesAcceptedFactsAndExplicitlyFailsInterruptedOperations()
    {
        using var browser = await SignIn("owner");
        var id = await Create(browser, ReferenceContent());
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>().CreateDbContextAsync(testContext.CancellationToken))
        {
            var state = await context.Set<CharacterBuildRecord>().Include(record => record.Character).SingleAsync(testContext.CancellationToken);
            state.Revision = 1;
            state.Status = "pending";
            state.OperationId = Guid.NewGuid();
            context.Entry(state.Character).Property(root => root.Name).CurrentValue = "Durably accepted";
            context.Add(new CharacterEditOperationRecord { CharacterId = state.CharacterId, OperationId = state.OperationId.Value, Revision = 1, Fingerprint = "restart" });
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder().WithStarlightsApplication()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        var restored = await Build(reopened, id);
        restored.Name.Should().Be("Durably accepted");
        restored.Revision.Should().Be(1);
        restored.Status.Should().Be("failed");
        restored.Failure.Should().Contain("restart");
        restored.Sheet.Should().BeNull();
    }

    private async Task<CharacterBuildResponse> Build(HttpClient browser, Guid id)
    {
        return (await browser.GetFromJsonAsync<CharacterBuildResponse>($"/api/characters/{id}/build", testContext.CancellationToken))!;
    }

    [TestMethod]
    public async Task AbilityGeneration_PersistsDiceAcrossAssignmentsRetriesMethodSwitchesAndRestart()
    {
        using var browser = await SignIn("owner");
        var id = await Create(browser, ReferenceContent());
        var initial = await Build(browser, id);
        initial.AbilityGeneration.Method.Should().Be("standard-array");
        initial.AbilityGeneration.Rolls.Should().BeEmpty();
        initial.Abilities.Select(ability => ability.Input).Should().Equal(15, 14, 13, 12, 10, 8);
        var rollRequest = new ChangeCharacterAbilityGenerationRequest(0, Guid.NewGuid(), "application-rolls", ConfirmReplacement: true);
        var rolled = await Action(browser, id, "ability-generation", rollRequest);
        rolled.AbilityGeneration.Rolls.Should().HaveCount(6);
        foreach (var roll in rolled.AbilityGeneration.Rolls)
        {
            roll.Dice.Should().HaveCount(4).And.OnlyContain(die => die >= 1 && die <= 6);
            roll.Total.Should().Be(roll.Dice.OrderDescending().Take(3).Sum());
        }
        rolled.Abilities.Select(ability => ability.Input).Should().Equal(rolled.AbilityGeneration.Rolls.Select(roll => (int?)roll.Total));
        rolled.Abilities.Should().OnlyContain(ability => !ability.IsFallback && ability.Issue == null);
        var inputs = rolled.Abilities.Select((ability, index) => (ability.Id, rolled.AbilityGeneration.Rolls[5 - index].Total))
            .ToDictionary(pair => pair.Id, pair => pair.Total);
        var assigned = await Action(browser, id, "ability-scores", new AssignCharacterAbilitiesRequest(1, Guid.NewGuid(), inputs));
        assigned.Abilities.Select(ability => ability.Score).Should().Equal(inputs.Values.Select(value => (int?)value));
        assigned.Abilities.Select(ability => ability.Modifier).Should().Equal(inputs.Values.Select(value => (int?)Math.Floor((value - 10) / 2d)));
        var replay = await Action(browser, id, "ability-generation", rollRequest);
        replay.AcceptedRevision.Should().Be(1);
        replay.Revision.Should().Be(2);
        replay.AbilityGeneration.Rolls.Should().BeEquivalentTo(rolled.AbilityGeneration.Rolls);
        using var unconfirmed = await Write(browser, $"/api/characters/{id}/ability-generation",
            new ChangeCharacterAbilityGenerationRequest(2, Guid.NewGuid(), "point-buy"));
        unconfirmed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Build(browser, id)).Revision.Should().Be(2);
        var switched = await Action(browser, id, "ability-generation", new ChangeCharacterAbilityGenerationRequest(2, Guid.NewGuid(), "point-buy", ConfirmReplacement: true));
        switched.Abilities.Select(ability => ability.Input).Should().Equal(8, 8, 8, 8, 8, 8);
        switched.AbilityGeneration.PointsSpent.Should().Be(0);
        switched.AbilityGeneration.PointsRemaining.Should().Be(27);
        switched.AbilityGeneration.Rolls.Should().BeEquivalentTo(rolled.AbilityGeneration.Rolls);
        var back = await Action(browser, id, "ability-generation", new ChangeCharacterAbilityGenerationRequest(3, Guid.NewGuid(), "application-rolls", ConfirmReplacement: true));
        back.AbilityGeneration.Rolls.Should().BeEquivalentTo(rolled.AbilityGeneration.Rolls);
        back.Abilities.Select(ability => ability.Input).Should().Equal(rolled.AbilityGeneration.Rolls.Select(roll => (int?)roll.Total));
        using var rerollWithoutConfirmation = await Write(browser, $"/api/characters/{id}/ability-generation",
            new ChangeCharacterAbilityGenerationRequest(4, Guid.NewGuid(), "application-rolls", Reroll: true));
        rerollWithoutConfirmation.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var rerollRequest = new ChangeCharacterAbilityGenerationRequest(4, Guid.NewGuid(), "application-rolls", true, true);
        var rerolled = await Action(browser, id, "ability-generation", rerollRequest);
        rerolled.Abilities.Select(ability => ability.Input).Should().Equal(rerolled.AbilityGeneration.Rolls.Select(roll => (int?)roll.Total));
        var rerollReplay = await Action(browser, id, "ability-generation", rerollRequest);
        rerollReplay.Revision.Should().Be(5);
        rerollReplay.AbilityGeneration.Should().BeEquivalentTo(rerolled.AbilityGeneration);
        await Action(browser, id, "name", new NameCharacterRequest(5, Guid.NewGuid(), "Unrelated edit"));
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder().WithStarlightsApplication()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        var restored = await Build(reopened, id);
        restored.Revision.Should().Be(6);
        restored.AbilityGeneration.Should().BeEquivalentTo(rerolled.AbilityGeneration);
        restored.Abilities.Should().BeEquivalentTo(rerolled.Abilities);
        restored.Abilities.Should().OnlyContain(ability => !ability.IsFallback && ability.Issue == null);
        var stale = await Write(reopened, $"/api/characters/{id}/ability-generation",
            new ChangeCharacterAbilityGenerationRequest(4, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        using (stale)
        {
            stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        using var other = await SignIn("other");
        using var hidden = await Write(other, $"/api/characters/{id}/ability-generation",
            new ChangeCharacterAbilityGenerationRequest(6, Guid.NewGuid(), "physical-dice"));
        hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var noCsrf = await reopened.PostAsJsonAsync($"/api/characters/{id}/ability-generation",
            new ChangeCharacterAbilityGenerationRequest(6, Guid.NewGuid(), "physical-dice"), testContext.CancellationToken);
        noCsrf.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Build(reopened, id)).AbilityGeneration.Should().BeEquivalentTo(rerolled.AbilityGeneration);
    }

    [TestMethod]
    public async Task AbilityGeneration_PointBuyAndPhysicalDiceValidateBoundariesWithoutChangingRejectedFacts()
    {
        using var browser = await SignIn("owner");
        var id = await Create(browser, ReferenceContent());
        var state = await Action(browser, id, "ability-generation", new ChangeCharacterAbilityGenerationRequest(0, Guid.NewGuid(), "point-buy", ConfirmReplacement: true));
        state.Abilities.Select(ability => ability.Input).Should().Equal(8, 8, 8, 8, 8, 8);
        state.AbilityGeneration.PointsRemaining.Should().Be(27);
        state = await Action(browser, id, "ability-scores", new AssignCharacterAbilitiesRequest(1, Guid.NewGuid(),
            new() { ["strength"] = 15, ["dexterity"] = 15, ["constitution"] = 15, ["intelligence"] = 8, ["wisdom"] = 8, ["charisma"] = 8 }));
        state.AbilityGeneration.PointsSpent.Should().Be(27);
        state.AbilityGeneration.PointsRemaining.Should().Be(0);
        state.Abilities.Select(ability => ability.Modifier).Should().Equal(2, 2, 2, -1, -1, -1);
        foreach (var inputs in new[] {
            new Dictionary<string, int> { ["strength"] = 7 },
            new Dictionary<string, int> { ["strength"] = 16 },
            new Dictionary<string, int> { ["strength"] = 15, ["dexterity"] = 15, ["constitution"] = 15, ["intelligence"] = 9 }
        })
        {
            using var invalid = await Write(browser, $"/api/characters/{id}/ability-scores", new AssignCharacterAbilitiesRequest(2, Guid.NewGuid(), inputs));
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await Build(browser, id)).Should().BeEquivalentTo(state, options => options.Excluding(snapshot => snapshot.AcceptedRevision));
        }
        state = await Action(browser, id, "ability-generation", new ChangeCharacterAbilityGenerationRequest(2, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        state.Abilities.Should().OnlyContain(ability => ability.Input == null && ability.IsFallback);
        state.Abilities.Should().OnlyContain(ability => ability.Issue != null && ability.Issue.Contains("missing"));
        state.Abilities.Should().OnlyContain(ability => ability.BaseScore == 0);
        state = await Action(browser, id, "ability-scores", new AssignCharacterAbilitiesRequest(3, Guid.NewGuid(),
            new() { ["strength"] = 3, ["dexterity"] = 18, ["constitution"] = 18, ["intelligence"] = 3, ["wisdom"] = 10, ["charisma"] = 12 }));
        state.Abilities.Select(ability => ability.Score).Should().Equal(3, 18, 18, 3, 10, 12);
        state.Abilities.Select(ability => ability.Modifier).Should().Equal(-4, 4, 4, -4, 0, 1);
        state.AbilityGeneration.Rolls.Should().BeEmpty();
        foreach (var value in new[] { 0, 2, 19 })
        {
            using var invalid = await Write(browser, $"/api/characters/{id}/ability-scores",
                new AssignCharacterAbilitiesRequest(4, Guid.NewGuid(), new() { ["strength"] = value }));
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await invalid.Content.ReadAsStringAsync(testContext.CancellationToken)).Should().Contain("3 through 18");
        }
        using var fractional = await Write(browser, $"/api/characters/{id}/ability-scores",
            new { ExpectedRevision = 4, OperationId = Guid.NewGuid(), Inputs = new { strength = 3.5 } });
        fractional.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Build(browser, id)).Should().BeEquivalentTo(state, options => options.Excluding(snapshot => snapshot.AcceptedRevision));
    }

    [TestMethod]
    [Timeout(TestConstants.Timeout, CooperativeCancellation = true)]
    public async Task SignalR_UsesAuthenticatedOwnerGroupsAndSendsOnlyRevisionInvalidations()
    {
        using var owner = await SignIn("owner");
        using var other = await SignIn("other");
        var ownId = await Create(owner, ReferenceContent());
        var otherId = await Create(other, ReferenceContent());
        async Task<string> Connect(HttpClient browser)
        {
            using var negotiate = await Write(browser, "/api/characters/notifications/negotiate?negotiateVersion=1");
            negotiate.StatusCode.Should().Be(HttpStatusCode.OK);
            using var response = JsonDocument.Parse(await negotiate.Content.ReadAsStringAsync(testContext.CancellationToken));
            var token = response.RootElement.GetProperty("connectionToken").GetString()!;
            var address = "/api/characters/notifications?id=" + Uri.EscapeDataString(token);
            using var start = await browser.GetAsync(address, testContext.CancellationToken);
            start.StatusCode.Should().Be(HttpStatusCode.OK);
            var csrf = await browser.GetFromJsonAsync<AntiforgeryResponse>("/api/identity/antiforgery", testContext.CancellationToken);
            using var handshake = new HttpRequestMessage(HttpMethod.Post, address)
            { Content = new StringContent("{\"protocol\":\"json\",\"version\":1}\u001e", System.Text.Encoding.UTF8, "text/plain") };
            handshake.Headers.Add(csrf!.HeaderName, csrf.RequestToken);
            using var sent = await browser.SendAsync(handshake, testContext.CancellationToken);
            sent.StatusCode.Should().Be(HttpStatusCode.OK);
            var established = await browser.GetStringAsync(address, testContext.CancellationToken);
            established.Should().Contain("{}");
            return address;
        }
        var ownerAddress = await Connect(owner);
        var otherAddress = await Connect(other);
        await Action(owner, ownId, "name", new NameCharacterRequest(0, Guid.NewGuid(), "Never send this private name"));
        var ownEvent = await owner.GetStringAsync(ownerAddress, testContext.CancellationToken);
        ownEvent.Should().Contain("CharacterChanged").And.Contain(ownId.ToString()).And.NotContain("Never send this private name");
        await Action(other, otherId, "name", new NameCharacterRequest(0, Guid.NewGuid(), "Other private name"));
        var otherEvent = await other.GetStringAsync(otherAddress, testContext.CancellationToken);
        otherEvent.Should().Contain(otherId.ToString()).And.NotContain(ownId.ToString()).And.NotContain("Other private name");
        foreach (var message in ownEvent.Split('\u001e', StringSplitOptions.RemoveEmptyEntries))
        {
            using var payload = JsonDocument.Parse(message);
            if (!payload.RootElement.TryGetProperty("arguments", out var arguments))
            {
                continue;
            }

            arguments[0].EnumerateObject().Select(property => property.Name).Should().BeEquivalentTo(["characterId", "revision", "status"]);
        }
        using var ownerClose = await Write(owner, ownerAddress, method: HttpMethod.Delete);
        using var otherClose = await Write(other, otherAddress, method: HttpMethod.Delete);
    }

    private async Task<CharacterBuildResponse> Action(HttpClient browser, Guid id, string action, ICharacterEditRequest body)
    {
        using var response = await Write(browser, $"/api/characters/{id}/{action}", body);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken))!;
    }

    private static CreateCharacterRequest ReferenceContent(string? name = null, string rulesetId = "DND5E5")
    {
        return new()
        {
            Name = name,
            RulesetId = rulesetId,
            PackId = "srd-5.2.1",
            PackVersion = "0.2.0",
            CharacterElementId = "srd521:character:default"
        };
    }

    private static string LegacyRequestFingerprint(ICharacterEditRequest request)
    {
        var raw = JsonSerializer.SerializeToElement(request, request.GetType());
        static string Canonical(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.Object => "{" + string.Join(",", element.EnumerateObject()
                .OrderBy(property => property.Name, StringComparer.Ordinal)
                .Select(property => JsonSerializer.Serialize(property.Name) + ":" + Canonical(property.Value))) + "}",
            JsonValueKind.Array => "[" + string.Join(",", element.EnumerateArray().Select(Canonical)) + "]",
            _ => element.GetRawText()
        };
        return Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(request.GetType().Name + Canonical(raw))));
    }

    private async Task<Guid> Create(HttpClient browser, CreateCharacterRequest request)
    {
        using var response = await Write(browser, "/api/characters", request);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await response.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken);
        response.Headers.Location!.OriginalString.Should().Be($"/api/characters/{created!.Id}");
        return created.Id;
    }

    private async Task<HttpResponseMessage> Write(HttpClient browser, string path, object? body = null, HttpMethod? method = null)
    {
        var token = await browser.GetFromJsonAsync<AntiforgeryResponse>("/api/identity/antiforgery", testContext.CancellationToken)
            ?? throw new InvalidOperationException("Missing antiforgery response.");
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, path);
        request.Headers.Add(token.HeaderName, token.RequestToken);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await browser.SendAsync(request, testContext.CancellationToken);
    }

    private async Task<Character> PersistLegacyCharacter(string name)
    {
        var legacy = Character.Create(name);
        legacy.AddComponent(AppearanceComponent.Create(legacy.Id));
        legacy.AddComponent(ClassComponent.Create(legacy.Id));
        legacy.AddComponent(ProgressionComponent.Create(legacy.Id));
        var options = new DbContextOptionsBuilder<CharactersContext>()
            .UseSqlite($"Data Source={Path.Combine(_directory, "characters.db")};Pooling=False")
            .Options;
        await using var context = new CharactersContext(options);
        context.Set<Character>().Add(legacy);
        context.Entry(legacy).Property(character => character.OwnerId).CurrentValue = _ownerId;
        await context.SaveChangesAsync(testContext.CancellationToken);
        return legacy;
    }

    private async Task CorruptLegacyName(Guid id, string invalidState)
    {
        object value = invalidState switch
        {
            "whitespace" => "  ",
            "over-limit" => new string('x', 101),
            "non-text" => new byte[] { 0x37 },
            _ => throw new ArgumentOutOfRangeException(nameof(invalidState), invalidState, "Unsupported legacy name state.")
        };
        await using var context = new CharactersContext(new DbContextOptionsBuilder<CharactersContext>()
            .UseSqlite($"Data Source={Path.Combine(_directory, "characters.db")};Pooling=False")
            .Options);
        await context.Database.OpenConnectionAsync(testContext.CancellationToken);
        try
        {
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.CommandText = "UPDATE \"character\" SET \"name\" = @name WHERE \"id\" = @id";
            AddParameter(command, "@name", value);
            AddParameter(command, "@id", id);
            (await command.ExecuteNonQueryAsync(testContext.CancellationToken)).Should().Be(1);
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    private async Task<string> CaptureLegacyState(Guid id)
    {
        await using var context = new CharactersContext(new DbContextOptionsBuilder<CharactersContext>()
            .UseSqlite($"Data Source={Path.Combine(_directory, "characters.db")};Pooling=False")
            .Options);
        await context.Database.OpenConnectionAsync(testContext.CancellationToken);
        try
        {
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.CommandText = """
                SELECT typeof(c.name), quote(c.name), typeof(c.ruleset_id), quote(c.ruleset_id),
                       typeof(b.composition), quote(b.composition), typeof(b.navigation_json), quote(b.navigation_json),
                       typeof(b.revision), quote(b.revision), typeof(b.status), quote(b.status),
                       typeof(b.operation_id), quote(b.operation_id), typeof(b.failure), quote(b.failure),
                       typeof(b.sheet), quote(b.sheet), typeof(b.sheet_revision), quote(b.sheet_revision),
                       (SELECT COUNT(*) FROM character_build b2 WHERE b2.character_id = c.id),
                       (SELECT COUNT(*) FROM character_edit_operations o WHERE o.character_id = c.id)
                FROM character AS c LEFT JOIN character_build AS b ON b.character_id = c.id
                WHERE c.id = @id
                """;
            AddParameter(command, "@id", id);
            await using var reader = await command.ExecuteReaderAsync(testContext.CancellationToken);
            (await reader.ReadAsync(testContext.CancellationToken)).Should().BeTrue();
            return string.Join("|", Enumerable.Range(0, reader.FieldCount)
                .Select(index => reader.IsDBNull(index) ? "<NULL>" : reader.GetValue(index).ToString()));
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    private async Task AssertSavedStateConflict(HttpResponseMessage response, string privateName)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<CharacterConflictProblem>(testContext.CancellationToken);
        problem.Should().NotBeNull();
        problem!.Type.Should().Be("urn:starlights:character:saved-state-invalid");
        problem.Code.Should().Be("character.saved-state-invalid");
        problem.Title.Should().Be("Saved Character state is invalid.");
        problem.Status.Should().Be(409);
        problem.Detail.Should().Be("The saved Character cannot be read safely; no changes were made.");
        var body = await response.Content.ReadAsStringAsync(testContext.CancellationToken);
        body.Should().NotContain(privateName);
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}

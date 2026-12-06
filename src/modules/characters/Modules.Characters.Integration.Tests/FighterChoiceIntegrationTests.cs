using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using AwesomeAssertions;
using Modules.Characters.Integration.Tests;
using Starlights.Integration;
using Starlights.Integration.Extensions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Application.Content;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Identity.Features.Antiforgery;
using Starlights.Modules.Identity.Features.SignIn;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;
using Starlights.RuleSets.DND5E5.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Integration.Tests;

[TestClass]
public sealed partial class FighterChoiceIntegrationTests(TestContext testContext)
{
    private const string _password = "Character-fixture-only-42!";
    private const string _selection = "srd521:character:default/class";
    private const string _fighter = "srd521:class:fighter";
    private string _directory = null!;
    private IntegrationHost _host = null!;

    private sealed class PausableCalculation : ICharacterSheetCalculation
    {
        private readonly DndCharacterSheetCalculation _inner = new();
        public bool Pause { get; set; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<CharacterSheetResponse?> CalculateAsync(ICharacterBuildRules rules, ICharacterComposition composition)
        {
            if (Pause)
            {
                Started.TrySetResult();
                await Release.Task;
            }

            return await _inner.CalculateAsync(rules, composition);
        }
    }

    [TestInitialize]
    public async Task Initialize()
    {
        _directory = CharacterTestStorage.CreateDirectory("FighterChoice");
        // Historical tests create 1.1 through a predecessor catalog, rather than repinning a 1.3 character.
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: AddSuccessorFixture))
            .Build();
        using var scope = _host.Services.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountAdministration>();
        await accounts.CreateAsync("owner", _password, testContext.CancellationToken);
        await accounts.CreateAsync("other", _password, testContext.CancellationToken);
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        await _host.DisposeAsync();
        Directory.Delete(_directory, recursive: true);
    }

    [TestMethod]
    [DataRow("1.2.0")]
    [DataRow("1.3.0")]
    public async Task WeaponSuccessorAdvancementOptionsUseExactPinAndCurrentRevision(string version)
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: version == "1.2.0" ? AddWeaponFixture : null))
            .Build();
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = version,
            CharacterElementId = "srd521:character:default", Name = "Options"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync(testContext.CancellationToken));
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var saved = await ReadStored(id);
        var entry = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(saved.Composition))
            .Advancement!.Entries.Single().EntryId;
        var path = OptionsPath(id, entry, 3, saved.Revision)
            .Replace("expectedPackVersion=1.0.0", $"expectedPackVersion={version}", StringComparison.Ordinal);
        using var response = await owner.GetAsync(path, testContext.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        json.RootElement.GetProperty("sourceContent").GetProperty("packVersion").GetString().Should().Be(version);
        json.RootElement.GetProperty("sourceRevision").GetInt64().Should().Be(saved.Revision);
        json.RootElement.GetProperty("requiredNewGains").GetArrayLength().Should().Be(2);
        using var build = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        build.StatusCode.Should().Be(HttpStatusCode.OK);
        using var envelopeJson = JsonDocument.Parse(await build.Content.ReadAsStringAsync(testContext.CancellationToken));
        envelopeJson.RootElement.GetProperty("partialResults").TryGetProperty("featSenses", out var senses)
            .Should().Be(version == "1.3.0");
        if (version == "1.3.0")
        {
            senses.GetArrayLength().Should().Be(0);
        }

        (await ReadStored(id)).Should().Be(saved);
    }

    [TestMethod]
    public async Task DefaultFighterSuccessorNumericEditReplaysAndReopensWithoutRepinning()
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = "1.3.0",
            CharacterElementId = "srd521:character:default", Name = "Numeric successor"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync(testContext.CancellationToken));
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(0, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        await Action(owner, id, "ability-scores", new AssignCharacterAbilitiesRequest(1, Guid.NewGuid(),
            new Dictionary<string, int> { ["constitution"] = 14 }));
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(2, Guid.NewGuid(), _selection, [_fighter]));
        var entry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition))
            .Advancement!.Entries.Single().EntryId);
        var pin = new CharacterContentBinding("srd-5.2.1-f05", "1.3.0", "srd521:character:default");
        using (var level = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(3, pin, Guid.NewGuid(), entry, 4,
                       Enumerable.Range(2, 3).Select(value => new FighterFixedGainRequest(value, FixedGainMethod.Fixed)).ToArray())))
        {
            level.StatusCode.Should().Be(HttpStatusCode.OK, await level.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var selection = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:4"], "advancement");
        const string feat = "srd521:general-feat:ability-score-improvement";
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(4, Guid.NewGuid(), selection, [feat]));
        var edit = new FighterAbilityIncreaseEditRequest(5, pin, Guid.NewGuid(), selection, feat, "ability-increase",
            [new("srd521:ability:constitution", 2)]);
        using (var response = await Write(owner, $"/api/characters/{id}/advancement/ability-increases", edit))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("numericDecisions")[0].GetProperty("state").GetString().Should().Be("valid");
            json.RootElement.GetProperty("partialResults").GetProperty("statistics").EnumerateArray()
                .Single(item => item.GetProperty("semanticRole").GetString() == "maximum-hit-points")
                .GetProperty("value").GetInt32().Should().Be(40);
        }
        var saved = await ReadStored(id);
        using (var replay = await Write(owner, $"/api/characters/{id}/advancement/ability-increases", edit))
        {
            replay.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        (await ReadStored(id)).Should().Be(saved);
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        using var read = await reopened.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        read.StatusCode.Should().Be(HttpStatusCode.OK, await read.Content.ReadAsStringAsync(testContext.CancellationToken));
        using var result = JsonDocument.Parse(await read.Content.ReadAsStringAsync(testContext.CancellationToken));
        result.RootElement.GetProperty("build").GetProperty("content").GetProperty("packVersion").GetString().Should().Be("1.3.0");
        result.RootElement.GetProperty("numericDecisions")[0].GetProperty("state").GetString().Should().Be("valid");
        var envelope = (await read.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!;
        ValidateEnvelope(envelope, valid: true);
        var composition = new Ruleset().DeserializePersistedComposition(saved.Composition);
        var rules = (BuildRules)_host.Services.GetRequiredService<ICharacterBuildPolicyResolver>()
            .Required("DND5E5", pin);
        ValidateEnvelopeSources(envelope, rules, composition, valid: true);
        ValidateEnvelopeSources(envelope with { NumericDecisions = [] }, rules, composition, valid: false);
        ValidateEnvelope(envelope with
        {
            PartialResults = envelope.PartialResults with { CalculationRevision = envelope.Build.Revision + 1 }
        }, valid: false);
        ValidateEnvelope(envelope with
        {
            PartialResults = envelope.PartialResults with { Statistics = null }
        }, valid: false);
        ValidateEnvelope(envelope with { Advancement = envelope.Advancement with { Reasons = null! } }, valid: false);
        ValidateEnvelope(envelope with { Advancement = null! }, valid: false);
        ValidateEnvelope(envelope with { Advancement = envelope.Advancement with { Entries = [null!] } }, valid: false);
        ValidateEnvelope(envelope with { Build = envelope.Build with { Content = null! } }, valid: false);
        ValidateEnvelope(envelope with { Build = envelope.Build with { Selections = null! } }, valid: false);
        ValidateEnvelope(envelope with { NumericDecisions = null! }, valid: false);
        ValidateEnvelope(envelope with { NumericDecisions = [null!] }, valid: false);
        ValidateEnvelope(envelope with { ChoiceAnnotations = envelope.ChoiceAnnotations with { Selections = null! } }, valid: false);
        ValidateEnvelope(envelope with
        {
            PartialResults = envelope.PartialResults with { CalculationStatus = DndPartialResults.ProcessingStatus.Pending }
        }, valid: false);
        ValidateEnvelope(envelope with
        {
            Build = envelope.Build with { SheetReady = true, Sheet = null }
        }, valid: false);
        var statistics = envelope.PartialResults.Statistics!.ToArray();
        var resolved = Array.FindIndex(statistics, statistic => statistic.State == DndPartialResults.ResultState.Resolved);
        resolved.Should().BeGreaterThanOrEqualTo(0);
        statistics[resolved] = statistics[resolved] with { Value = null };
        ValidateEnvelope(envelope with
        {
            PartialResults = envelope.PartialResults with { Statistics = statistics }
        }, valid: false);
        ValidateEnvelope(envelope with
        {
            ChoiceAnnotations = envelope.ChoiceAnnotations with { Selections = [] }
        }, valid: false);
        var firstAnnotation = envelope.ChoiceAnnotations.Selections.First(item => item.OptionSupports.Count > 0);
        ValidateEnvelope(envelope with
        {
            ChoiceAnnotations = envelope.ChoiceAnnotations with
            {
                Selections = envelope.ChoiceAnnotations.Selections.Select(item => item == firstAnnotation
                    ? item with { OptionSupports = null! } : item).ToArray()
            }
        }, valid: false);
        ValidateEnvelope(envelope with
        {
            ChoiceAnnotations = envelope.ChoiceAnnotations with
            {
                Selections = envelope.ChoiceAnnotations.Selections.Select(item => item == firstAnnotation
                    ? item with { OptionSupports = item.OptionSupports.Skip(1).ToArray() } : item).ToArray()
            }
        }, valid: false);
        var numeric = envelope.NumericDecisions.Single();
        var increase = numeric.Intent!.Increases.Single();
        var dormantReason = new CharacterReasonResponse("decision.dormant", "Dormant.",
            new("selection", numeric.SelectionId, null), []);
        var falselyDormant = numeric with
        {
            State = DndNumericDecisionResponse.DecisionState.Inactive,
            Reasons = [dormantReason],
            Availability = new(DndNumericDecisionResponse.AvailabilityState.Unavailable, [dormantReason]),
            Intent = new([increase with { Applied = null, Suppressed = null }])
        };
        ValidateEnvelope(envelope with { NumericDecisions = [falselyDormant] }, valid: false);
        ValidateEnvelopeSources(envelope with { NumericDecisions = [falselyDormant] }, rules, composition, valid: false);
        ValidateEnvelopeSources(envelope with
        {
            NumericDecisions = [numeric with { Intent = new([increase with { Applied = 1, Suppressed = 1 }]) }]
        }, rules, composition, valid: false);
        var unresolvedReason = new CharacterReasonResponse("calculation.unresolved", "Unresolved.",
            new("selection", numeric.SelectionId, null), []);
        ValidateEnvelopeSources(envelope with
        {
            NumericDecisions = [numeric with
            {
                State = DndNumericDecisionResponse.DecisionState.Unresolved,
                Availability = new(DndNumericDecisionResponse.AvailabilityState.Unresolved, [unresolvedReason]),
                Reasons = [unresolvedReason], Intent = new([increase with { Applied = null, Suppressed = null }])
            }]
        }, rules, composition, valid: false);
        ValidateEnvelopeSources(envelope with
        {
            NumericDecisions = [numeric with
            {
                ParentEligibility = new(DndNumericDecisionResponse.QualificationState.Unmet, [unresolvedReason])
            }]
        }, rules, composition, valid: false);
        ValidateEnvelopeSources(envelope with
        {
            NumericDecisions = [numeric with
            {
                State = DndNumericDecisionResponse.DecisionState.Missing, Intent = null,
                Reasons = [new("decision.missing", "Missing.", new("selection", selection, null), [])]
            }]
        }, rules, composition, valid: false);
        ValidateEnvelope(envelope with
        {
            NumericDecisions = [numeric with { Intent = new([increase with { Applied = increase.Amount + 1 }]) }]
        }, valid: false);
        ValidateEnvelopeSources(envelope with
        {
            NumericDecisions = [numeric with { Intent = new([increase with { Amount = 1 }]) }]
        }, rules, composition, valid: false);
        ValidateEnvelope(envelope with
        {
            NumericDecisions = [numeric with { AnswerOccurrenceId = "wrong-occurrence" }]
        }, valid: false);
        ValidateEnvelope(envelope with
        {
            NumericDecisions = [numeric with
            {
                ImplementationSupport = new(DndNumericDecisionResponse.SupportState.Unsupported, [])
            }]
        }, valid: false);
        ValidateEnvelope(envelope with
        {
            HistoricalClassChoices =
            [
                new(numeric.SelectionId, numeric.ClassOrigin, DndHistoricalClassChoice.ChoiceState.Unresolved,
                    numeric.Reasons, [new(numeric.FeatId, "Feat", numeric.AnswerOccurrenceId)])
            ]
        }, valid: false);
        (await ReadStored(id)).Should().Be(saved);
    }

    private static void ValidateEnvelope(DndF05BuildResponse envelope, bool valid)
    {
        var validator = typeof(DndF05BuildResponse).Assembly.GetType(
            "Starlights.RuleSets.DND5E5.Endpoints.Advancement.DndF05EnvelopeValidator", throwOnError: true)!;
        var method = validator.GetMethod("Validate", BindingFlags.Static | BindingFlags.NonPublic)!;
        if (valid)
        {
            method.Invoke(null, [envelope]);
            return;
        }
        Action invoke = () => method.Invoke(null, [envelope]);
        var failure = invoke.Should().Throw<TargetInvocationException>().Which.InnerException
            .Should().BeOfType<CharacterCapabilityEditConflictException>().Which;
        failure.Code.Should().Be("character.calculation-unavailable");
    }

    private static void ValidateEnvelopeSources(DndF05BuildResponse envelope, BuildRules rules,
        ICharacterComposition composition, bool valid)
    {
        var validator = typeof(DndF05BuildResponse).Assembly.GetType(
            "Starlights.RuleSets.DND5E5.Endpoints.Advancement.DndF05EnvelopeValidator", throwOnError: true)!;
        var method = validator.GetMethod("ValidateSources", BindingFlags.Static | BindingFlags.NonPublic)!;
        // IncludeWeaponFields is deliberately not serialized; restore it when validating a
        // real HTTP-deserialized copy against the original pin and same immutable view.
        typeof(DndPartialResults).GetProperty("IncludeWeaponFields", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(envelope.PartialResults, rules.Content.PackVersion is "1.2.0" or "1.3.0");
        typeof(DndPartialResults).GetProperty("IncludeFeatSenseFields", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(envelope.PartialResults, rules.Content.PackId == "srd-5.2.1-f05"
                && rules.Content.PackVersion == "1.3.0");
        var view = rules.View(composition);
        if (valid)
        {
            method.Invoke(null, [envelope, rules, composition, view]);
            return;
        }
        Action invoke = () => method.Invoke(null, [envelope, rules, composition, view]);
        var failure = invoke.Should().Throw<TargetInvocationException>().Which.InnerException
            .Should().BeOfType<CharacterCapabilityEditConflictException>().Which;
        failure.Code.Should().Be("character.calculation-unavailable");
    }

    [TestMethod]
    public async Task EpicBoonNumericEffectsRespectEarlierAsiCapAndReplacement()
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = "1.3.0",
            CharacterElementId = "srd521:character:default", Name = "Epic"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(0, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        await Action(owner, id, "ability-scores", new AssignCharacterAbilitiesRequest(1, Guid.NewGuid(),
            new() { ["strength"] = 17, ["dexterity"] = 12, ["constitution"] = 14 }));
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(2, Guid.NewGuid(), _selection, [_fighter]));
        var state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(3, Guid.NewGuid(),
            "srd521:character:default/background", ["srd521:background:soldier"]));
        var increase = state.Selections.Single(item => item.Id.EndsWith("/ability-increases", StringComparison.Ordinal));
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(),
            increase.Id, ["srd521:soldier-increases:str-con"]));
        var pin = new CharacterContentBinding("srd-5.2.1-f05", "1.3.0", "srd521:character:default");
        var entry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition))
            .Advancement!.Entries.Single().EntryId);
        using (var level = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(state.Revision, pin, Guid.NewGuid(), entry, 19,
                       Enumerable.Range(2, 18).Select(value => new FighterFixedGainRequest(value, FixedGainMethod.Fixed)).ToArray())))
        {
            level.StatusCode.Should().Be(HttpStatusCode.OK, await level.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var saved = await ReadStored(id);
        var asiSelection = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:4"], "advancement");
        const string asi = "srd521:general-feat:ability-score-improvement";
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(saved.Revision, Guid.NewGuid(), asiSelection, [asi]));
        using (var edit = await Write(owner, $"/api/characters/{id}/advancement/ability-increases",
                   new FighterAbilityIncreaseEditRequest(state.Revision, pin, Guid.NewGuid(), asiSelection, asi,
                       "ability-increase", [new("srd521:ability:strength", 2)])))
        {
            edit.StatusCode.Should().Be(HttpStatusCode.OK, await edit.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var boonSelection = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:19"], "advancement");
        foreach (var boon in new[] { "combat-prowess", "dimensional-travel", "fate", "irresistible-offense", "night-spirit" })
        {
            saved = await ReadStored(id);
            var feat = $"srd521:epic-boon:{boon}";
            state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(saved.Revision, Guid.NewGuid(),
                boonSelection, [feat]));
            using var edit = await Write(owner, $"/api/characters/{id}/advancement/ability-increases",
                new FighterAbilityIncreaseEditRequest(state.Revision, pin, Guid.NewGuid(), boonSelection, feat,
                    "ability-increase", [new("srd521:ability:strength", 1)]));
            edit.StatusCode.Should().Be(HttpStatusCode.OK, await edit.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await edit.Content.ReadAsStringAsync(testContext.CancellationToken));
            var root = json.RootElement;
            root.GetProperty("build").GetProperty("abilities").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == "strength").GetProperty("score").GetInt32().Should().Be(21);
            var decisions = root.GetProperty("numericDecisions").EnumerateArray().ToArray();
            decisions.Single(item => item.GetProperty("featId").GetString() == feat).GetProperty("state").GetString().Should().Be("valid");
            var asiIntent = decisions.Single(item => item.GetProperty("featId").GetString() == asi)
                .GetProperty("intent").GetProperty("increases")[0];
            asiIntent.GetProperty("applied").GetInt32().Should().Be(1);
            asiIntent.GetProperty("suppressed").GetInt32().Should().Be(1);
            var source = FighterChoiceIdentity.Answer(entry, [_fighter, "class-level:19"], "advancement", feat);
            root.GetProperty("partialResults").GetProperty("entries").EnumerateArray()
                .Should().Contain(item => item.GetProperty("sources").EnumerateArray().Any(value => value.GetString() == source));
        }
        saved = await ReadStored(id);
        using (var lower = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 18, [])))
        {
            lower.StatusCode.Should().Be(HttpStatusCode.OK, await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("abilities").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == "strength").GetProperty("score").GetInt32().Should().Be(20);
            json.RootElement.GetProperty("numericDecisions").EnumerateArray()
                .Single(item => item.GetProperty("featId").GetString() == "srd521:epic-boon:night-spirit")
                .GetProperty("state").GetString().Should().Be("inactive");
        }
        var reduced = await ReadStored(id);
        using (var restore = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(reduced.Revision, pin, Guid.NewGuid(), entry, 19, [])))
        {
            restore.StatusCode.Should().Be(HttpStatusCode.OK, await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        saved = await ReadStored(id);
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        using var read = await reopened.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        using var reopenedJson = JsonDocument.Parse(await read.Content.ReadAsStringAsync(testContext.CancellationToken));
        reopenedJson.RootElement.GetProperty("build").GetProperty("abilities").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == "strength").GetProperty("score").GetInt32().Should().Be(21);
        (await ReadStored(id)).Should().Be(saved);
    }

    [TestMethod]
    public async Task TruesightIsSourcedIndependentOfNumericChildAndSpellRecallRemainsUnsupported()
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = "1.3.0",
            CharacterElementId = "srd521:character:default", Name = "Unsupported boons"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(0, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        await Action(owner, id, "ability-scores", new AssignCharacterAbilitiesRequest(1, Guid.NewGuid(),
            new() { ["constitution"] = 14, ["wisdom"] = 15 }));
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(2, Guid.NewGuid(), _selection, [_fighter]));
        var entry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition))
            .Advancement!.Entries.Single().EntryId);
        var pin = new CharacterContentBinding("srd-5.2.1-f05", "1.3.0", "srd521:character:default");
        using (var level = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(3, pin, Guid.NewGuid(), entry, 19,
                       Enumerable.Range(2, 18).Select(value => new FighterFixedGainRequest(value, FixedGainMethod.Fixed)).ToArray())))
        {
            level.StatusCode.Should().Be(HttpStatusCode.OK, await level.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var selection = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:6"], "advancement");
        using var read = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await read.Content.ReadAsStringAsync(testContext.CancellationToken));
        var root = json.RootElement;
        var envelope = (await read.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!;
        ValidateEnvelope(envelope, valid: true);
        var annotation = envelope.ChoiceAnnotations.Selections.Single(item => item.SelectionId == selection);
        var unsupported = annotation.OptionSupports.Single(item => item.OptionId == "srd521:epic-boon:spell-recall");
        var altered = annotation with
        {
            OptionSupports = annotation.OptionSupports.Select(item => item == unsupported
                ? item with { ImplementationSupport = new(DndNumericDecisionResponse.SupportState.Unsupported, []) }
                : item).ToArray()
        };
        ValidateEnvelope(envelope with
        {
            ChoiceAnnotations = envelope.ChoiceAnnotations with
            {
                Selections = envelope.ChoiceAnnotations.Selections.Select(item => item == annotation ? altered : item).ToArray()
            }
        }, valid: false);
        var supports = root.GetProperty("choiceAnnotations").GetProperty("selections").EnumerateArray()
            .Single(item => item.GetProperty("selectionId").GetString() == selection).GetProperty("optionSupports");
        var before = await ReadStored(id);
        const string feat = "srd521:epic-boon:truesight";
        supports.EnumerateArray().Single(item => item.GetProperty("optionId").GetString() == feat)
            .GetProperty("implementationSupport").GetProperty("state").GetString().Should().Be("supported");
        supports.EnumerateArray().Single(item => item.GetProperty("optionId").GetString() == "srd521:epic-boon:spell-recall")
            .GetProperty("implementationSupport").GetProperty("state").GetString().Should().Be("unsupported");
        using (var chooseSpell = await Write(owner, $"/api/characters/{id}/choices",
                   new RecordCharacterChoiceRequest(before.Revision, Guid.NewGuid(), selection, ["srd521:epic-boon:spell-recall"])))
        {
            chooseSpell.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
        var chosen = await Action(owner, id, "choices",
            new RecordCharacterChoiceRequest(before.Revision, Guid.NewGuid(), selection, [feat]));
        var source = FighterChoiceIdentity.Answer(entry, [_fighter, "class-level:6"], "advancement", feat);
        async Task<DndF05BuildResponse> Current()
        {
            using var response = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            return (await response.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!;
        }
        var missing = await Current();
        ValidateEnvelope(missing, true);
        var sense = missing.PartialResults.FeatSenses.Should().ContainSingle().Subject;
        sense.EffectId.Should().Be("truesight");
        sense.State.Should().Be(DndPartialResults.ResultState.Resolved);
        sense.RangeFeet.Should().Be(60);
        sense.Sources.Should().Equal(source);
        missing.NumericDecisions.Single(item => item.FeatId == feat).State.Should().Be(DndNumericDecisionResponse.DecisionState.Missing);
        missing.Build.SheetReady.Should().BeFalse();
        missing.Build.Sheet.Should().BeNull();
        missing.Build.ReadinessIssues.Should().Contain(item => item.Code == "sense.sheet-projection-unavailable");
        var composition = new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition);
        using var scope = _host.Services.CreateScope();
        var rules = scope.ServiceProvider.GetRequiredService<ICharacterBuildPolicyResolver>().Required("DND5E5", pin);
        (await new DndCharacterSheetCalculation().CalculateAsync(rules, composition)).Should().BeNull();
        ValidateEnvelopeSources(missing, (BuildRules)rules, composition, true);
        // A forged generic selection list must not erase a real missing child.
        ValidateEnvelopeSources(missing with
        {
            Build = missing.Build with
            {
                Selections = missing.Build.Selections.Where(item => item.Id != selection).ToArray()
            },
            NumericDecisions = missing.NumericDecisions.Where(item => item.SelectionId != selection).ToArray()
        }, (BuildRules)rules, composition, false);
        ValidateEnvelope(missing with { PartialResults = missing.PartialResults with
            { FeatSenses = [sense with { RangeFeet = 59 }] } }, false);
        ValidateEnvelope(missing with { PartialResults = missing.PartialResults with
            { FeatSenses = [sense with { State = DndPartialResults.ResultState.Unresolved }] } }, false);
        ValidateEnvelope(missing with { PartialResults = missing.PartialResults with
            { FeatSenses = null } }, false);
        ValidateEnvelope(missing with { PartialResults = missing.PartialResults with
            { FeatSenses = [sense, sense] } }, false);
        ValidateEnvelope(missing with { PartialResults = missing.PartialResults with
            { FeatSenses = [sense with { Sources = null! }] } }, false);
        ValidateEnvelope(missing with { PartialResults = missing.PartialResults with
            { FeatSenses = [sense with { Kind = (DndPartialResults.SenseKind)99 }] } }, false);
        ValidateEnvelope(missing with { Build = missing.Build with { ReadinessIssues = [] } }, false);
        ValidateEnvelopeSources(missing with { PartialResults = missing.PartialResults with
            { FeatSenses = [sense with { Sources = ["forged"] }] } }, (BuildRules)rules, composition, false);
        ValidateEnvelopeSources(missing with { PartialResults = missing.PartialResults with
            { FeatSenses = [] } }, (BuildRules)rules, composition, false);
        using (var invalid = await Write(owner, $"/api/characters/{id}/advancement/ability-increases",
                   new FighterAbilityIncreaseEditRequest(chosen.Revision, pin, Guid.NewGuid(), selection, feat,
                       "ability-increase", [new("srd521:ability:wisdom", 2)])))
        {
            invalid.StatusCode.Should().NotBe(HttpStatusCode.OK);
        }

        (await Current()).PartialResults.FeatSenses.Should().ContainSingle(item => item.RangeFeet == 60);
        using (var edit = await Write(owner, $"/api/characters/{id}/advancement/ability-increases",
                   new FighterAbilityIncreaseEditRequest(chosen.Revision, pin, Guid.NewGuid(), selection, feat,
                       "ability-increase", [new("srd521:ability:wisdom", 1)])))
        {
            edit.StatusCode.Should().Be(HttpStatusCode.OK, await edit.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var valid = await Current();
        valid.NumericDecisions.Single(item => item.FeatId == feat).State.Should().Be(DndNumericDecisionResponse.DecisionState.Valid);
        valid.PartialResults.FeatSenses.Should().ContainSingle(item => item.RangeFeet == 60 && item.Sources.Single() == source);
        var saved = await ReadStored(id);
        saved.Sheet.Should().BeNull();
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
                         .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Sheet = JsonSerializer.Serialize(new CharacterSheetResponse([], [], [], 0));
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        var generic = (await owner.GetFromJsonAsync<CharacterBuildResponse>($"/api/characters/{id}/build", testContext.CancellationToken))!;
        generic.SheetReady.Should().BeFalse();
        generic.Sheet.Should().BeNull();
        generic.ReadinessIssues.Should().Contain(item => item.Code == "sense.sheet-projection-unavailable");
        (await Current()).Build.Sheet.Should().BeNull();
        foreach (var status in new[] { "pending", "failed" })
        {
            await using var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
                .CreateDbContextAsync(testContext.CancellationToken);
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Status = status;
            await context.SaveChangesAsync(testContext.CancellationToken);
            var pending = await Current();
            pending.PartialResults.FeatSenses.Should().BeNull();
            pending.Build.Sheet.Should().BeNull();
            pending.Build.SheetReady.Should().BeFalse();
            ValidateEnvelope(pending, true);
            ValidateEnvelope(pending with { PartialResults = pending.PartialResults with
                { FeatSenses = [sense] } }, false);
            using var raw = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
            raw.StatusCode.Should().Be(HttpStatusCode.OK);
            using var rawJson = JsonDocument.Parse(await raw.Content.ReadAsStringAsync(testContext.CancellationToken));
            rawJson.RootElement.GetProperty("partialResults").GetProperty("featSenses").ValueKind
                .Should().Be(JsonValueKind.Null);
        }
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
                         .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Status = "ready";
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        using (var lower = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 18, [])))
        {
            lower.StatusCode.Should().Be(HttpStatusCode.OK, await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var unmet = await Current();
        unmet.PartialResults.FeatSenses.Should().BeEmpty();
        unmet.NumericDecisions.Single(item => item.FeatId == feat).State.Should().Be(DndNumericDecisionResponse.DecisionState.Invalid);
        var reduced = await ReadStored(id);
        using (var lowerAgain = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(reduced.Revision, pin, Guid.NewGuid(), entry, 5, [])))
        {
            lowerAgain.StatusCode.Should().Be(HttpStatusCode.OK, await lowerAgain.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var dormant = await Current();
        dormant.PartialResults.FeatSenses.Should().BeEmpty();
        dormant.NumericDecisions.Single(item => item.FeatId == feat).State.Should().Be(DndNumericDecisionResponse.DecisionState.Inactive);
        reduced = await ReadStored(id);
        using (var restore = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(reduced.Revision, pin, Guid.NewGuid(), entry, 19, [])))
        {
            restore.StatusCode.Should().Be(HttpStatusCode.OK, await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        (await Current()).PartialResults.FeatSenses.Should().ContainSingle(item => item.RangeFeet == 60 && item.Sources.Single() == source);
        var restored = await ReadStored(id);
        var original = (CharacterComposition)new Ruleset().DeserializePersistedComposition(restored.Composition);
        var facts = BuildRules.Facts(original);
        var advancement = facts.Advancement!;
        async Task SeedChoices(IReadOnlyList<FighterAdvancementFacts.ClassChoice> choices)
        {
            var altered = new FighterAdvancementFacts(2, advancement.Entries, choices,
                advancement.HitPointGains, advancement.AbilityIncreases);
            var seeded = new CharacterComposition(original.Build, new BuildFacts(facts.Choices, facts.Inputs,
                facts.Receipts, facts.ArmorId, facts.WeaponId, facts.AbilityGeneration, facts.OptionOverrides,
                facts.SourceIds, altered, facts.WieldIntents));
            await using var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
                .CreateDbContextAsync(testContext.CancellationToken);
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Composition = JsonSerializer.Serialize(seeded, typeof(CharacterComposition));
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        // These are deliberately seeded retained histories, not accepted edits.
        await SeedChoices(advancement.ClassChoices.Concat([
            new(entry.ToString("D"), [_fighter, "class-level:8"], "advancement", [feat])
        ]).ToArray());
        (await Current()).PartialResults.FeatSenses.Should().BeEmpty();
        await SeedChoices(advancement.ClassChoices.Select(choice =>
            choice.DecisionId == "advancement" && choice.GrantPath.SequenceEqual([_fighter, "class-level:6"])
                ? choice with { Answers = [feat, "srd521:general-feat:ability-score-improvement"] } : choice).ToArray());
        (await Current()).PartialResults.FeatSenses.Should().BeEmpty();
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
                         .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Composition = restored.Composition;
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        using var reopenedRead = await reopened.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        reopenedRead.StatusCode.Should().Be(HttpStatusCode.OK);
        var reopenedEnvelope = (await reopenedRead.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!;
        reopenedEnvelope.PartialResults.FeatSenses.Should().ContainSingle(item => item.RangeFeet == 60 && item.Sources.Single() == source);
    }

    [TestMethod]
    public async Task GrapplerNumericIntentRequiresIndependentPrerequisiteAndSurvivesLevelChanges()
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = "1.3.0",
            CharacterElementId = "srd521:character:default", Name = "Grappler"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(0, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        await Action(owner, id, "ability-scores", new AssignCharacterAbilitiesRequest(1, Guid.NewGuid(),
            new() { ["strength"] = 13, ["dexterity"] = 12, ["constitution"] = 14 }));
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(2, Guid.NewGuid(), _selection, [_fighter]));
        var pin = new CharacterContentBinding("srd-5.2.1-f05", "1.3.0", "srd521:character:default");
        var entry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition))
            .Advancement!.Entries.Single().EntryId);
        using (var level = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(3, pin, Guid.NewGuid(), entry, 4,
                       Enumerable.Range(2, 3).Select(value => new FighterFixedGainRequest(value, FixedGainMethod.Fixed)).ToArray())))
        {
            level.StatusCode.Should().Be(HttpStatusCode.OK, await level.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var selection = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:4"], "advancement");
        const string feat = "srd521:general-feat:grappler";
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(4, Guid.NewGuid(), selection, [feat]));
        var edit = new FighterAbilityIncreaseEditRequest(5, pin, Guid.NewGuid(), selection, feat, "ability-increase",
            [new("srd521:ability:strength", 1)]);
        DndNumericDecisionResponse validChild;
        using (var numeric = await Write(owner, $"/api/characters/{id}/advancement/ability-increases", edit))
        {
            numeric.StatusCode.Should().Be(HttpStatusCode.OK, await numeric.Content.ReadAsStringAsync(testContext.CancellationToken));
            validChild = (await numeric.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!
                .NumericDecisions.Single(item => item.FeatId == feat);
            using var json = JsonDocument.Parse(await numeric.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("numericDecisions")[0].GetProperty("state").GetString().Should().Be("valid");
            json.RootElement.GetProperty("build").GetProperty("abilities").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == "strength").GetProperty("score").GetInt32().Should().Be(14);
            var source = FighterChoiceIdentity.Answer(entry, [_fighter, "class-level:4"], "advancement", feat);
            json.RootElement.GetProperty("partialResults").GetProperty("entries").EnumerateArray()
                .Count(item => item.GetProperty("sources").EnumerateArray().Any(value => value.GetString() == source)).Should().Be(3);
        }
        var saved = await ReadStored(id);
        using (var invalid = await Write(owner, $"/api/characters/{id}/advancement/ability-increases",
                   edit with { ExpectedRevision = saved.Revision, OperationId = Guid.NewGuid(),
                       Increases = [new("srd521:ability:constitution", 1)] }))
        {
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        (await ReadStored(id)).Should().Be(saved);
        var changed = await Action(owner, id, "ability-scores", new AssignCharacterAbilitiesRequest(saved.Revision, Guid.NewGuid(),
            new() { ["strength"] = 12, ["dexterity"] = 12, ["constitution"] = 14 }));
        changed.Abilities.Single(value => value.Id == "strength").Score.Should().NotBe(13);
        using (var read = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            read.StatusCode.Should().Be(HttpStatusCode.OK, await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            var invalid = (await read.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!;
            var child = invalid.NumericDecisions.Single(item => item.FeatId == feat);
            child.State.Should().Be(DndNumericDecisionResponse.DecisionState.Invalid);
            child.Availability.State.Should().Be(DndNumericDecisionResponse.AvailabilityState.Unavailable);
            child.ParentRelationship.Should().Be(DndNumericDecisionResponse.ParentRelationshipState.Selected);
            child.ParentEligibility!.State.Should().Be(DndNumericDecisionResponse.QualificationState.Unmet);
            child.AnswerOccurrenceId.Should().Be(FighterChoiceIdentity.Answer(entry, [_fighter, "class-level:4"], "advancement", feat));
            var retained = child.Intent!.Increases.Should().ContainSingle().Subject;
            retained.AbilityId.Should().Be("srd521:ability:strength");
            retained.Amount.Should().Be(1);
            retained.Source.Should().Be(child.AnswerOccurrenceId);
            retained.Applied.Should().BeNull();
            retained.Suppressed.Should().BeNull();
            invalid.Build.SheetReady.Should().BeFalse();
            invalid.Build.Sheet.Should().BeNull();
            invalid.PartialResults.Entries!.Should().NotContain(item => item.Sources.Contains(child.AnswerOccurrenceId));
            var invalidComposition = new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition);
            var invalidRules = (BuildRules)_host.Services.GetRequiredService<ICharacterBuildPolicyResolver>()
                .Required("DND5E5", pin);
            ValidateEnvelopeSources(invalid, invalidRules, invalidComposition, true);
            // The very same saved child cannot claim its earlier active result after
            // the independent Strength prerequisite becomes unmet.
            ValidateEnvelopeSources(invalid with { NumericDecisions = [validChild] },
                invalidRules, invalidComposition, false);
        }
        changed = await Action(owner, id, "ability-scores", new AssignCharacterAbilitiesRequest(changed.Revision, Guid.NewGuid(),
            new() { ["strength"] = 13, ["dexterity"] = 12, ["constitution"] = 14 }));
        using (var restoredRead = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            restoredRead.StatusCode.Should().Be(HttpStatusCode.OK, await restoredRead.Content.ReadAsStringAsync(testContext.CancellationToken));
            var restoredChild = (await restoredRead.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!
                .NumericDecisions.Single(item => item.FeatId == feat);
            restoredChild.State.Should().Be(DndNumericDecisionResponse.DecisionState.Valid);
            restoredChild.Intent!.Increases.Single().Applied.Should().Be(1);
        }
        using (var lower = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(changed.Revision, pin, Guid.NewGuid(), entry, 1, [])))
        {
            lower.StatusCode.Should().Be(HttpStatusCode.OK, await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var lowered = await ReadStored(id);
        using (var dormantRead = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            dormantRead.StatusCode.Should().Be(HttpStatusCode.OK, await dormantRead.Content.ReadAsStringAsync(testContext.CancellationToken));
            var dormant = (await dormantRead.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!;
            var child = dormant.NumericDecisions.Single(item => item.FeatId == feat);
            child.State.Should().Be(DndNumericDecisionResponse.DecisionState.Inactive);
            child.Intent!.Increases.Single().Source.Should().Be(validChild.AnswerOccurrenceId);
            var loweredComposition = new Ruleset().DeserializePersistedComposition(lowered.Composition);
            var loweredRules = (BuildRules)_host.Services.GetRequiredService<ICharacterBuildPolicyResolver>()
                .Required("DND5E5", pin);
            ValidateEnvelopeSources(dormant, loweredRules, loweredComposition, true);
            ValidateEnvelopeSources(dormant with { NumericDecisions = [validChild] },
                loweredRules, loweredComposition, false);
        }
        using var restore = await Write(owner, $"/api/characters/{id}/advancement",
            new FighterAdvancementEditRequest(lowered.Revision, pin, Guid.NewGuid(), entry, 4, []));
        restore.StatusCode.Should().Be(HttpStatusCode.OK, await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
        using var restored = JsonDocument.Parse(await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
        restored.RootElement.GetProperty("numericDecisions")[0].GetProperty("state").GetString().Should().Be("valid");
    }

    [TestMethod]
    public async Task CompleteFighterSheetRequiresDecisionsAndTracksArmedLevelRestoration()
    {
        await _host.DisposeAsync();
        var calculation = new PausableCalculation();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(services => services.AddSingleton<ICharacterSheetCalculation>(calculation))
            .Build();
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = "1.3.0",
            CharacterElementId = "srd521:character:default", Name = "Complete fighter"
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
            new() { ["strength"] = 15, ["dexterity"] = 14, ["constitution"] = 13, ["intelligence"] = 8, ["wisdom"] = 10, ["charisma"] = 12 }));
        await Choose("/ability-increases", "srd521:soldier-increases:str-con");
        await Choose("/skills", "srd521:skill:insight", "srd521:skill:survival");
        await Choose("/skillful", "srd521:skill:perception");
        await Choose("/gaming-set", "srd521:gaming-set:dice");
        await Choose("/versatile", "srd521:origin-feat:alert");
        await Choose("/fighting-style", "srd521:fighting-style:defense");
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
        var pin = new CharacterContentBinding("srd-5.2.1-f05", "1.3.0", "srd521:character:default");
        var levelOneSword = state.OwnedItems.Single(item => item.Name == "Greatsword");
        using (var wield = await Write(owner, $"/api/characters/{id}/advancement/wield",
                   new FighterWieldEditRequest(state.Revision, pin, Guid.NewGuid(), levelOneSword.Id, null)))
        {
            wield.StatusCode.Should().Be(HttpStatusCode.OK, await wield.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        state = (await ReadMasteryEnvelope(owner, id)).Build;
        state.SheetReady.Should().BeFalse();
        var unresolvedReview = state.Stages.Single(stage => stage.Id == "review");
        unresolvedReview.State.Should().Be("unavailable");
        unresolvedReview.Reasons.Should().Contain(reason => reason.Code == "calculation.unresolved"
            && reason.Subject.Kind == "occurrence" && reason.Subject.Id == "sheet-presentation");
        await Choose("/masteries", "srd521:mastery:greatclub", "srd521:mastery:flail", "srd521:mastery:spear");
        state = (await ReadMasteryEnvelope(owner, id)).Build;
        state.BuildComplete.Should().BeTrue();
        state.SheetReady.Should().BeTrue();
        state.ReadinessIssues.Should().BeEmpty();
        var readyReview = state.Stages.Single(stage => stage.Id == "review");
        readyReview.State.Should().Be("complete");
        readyReview.Reasons.Should().BeEmpty();
        var armed = await ReadStored(id);
        var armedFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(armed.Composition));
        armedFacts.WeaponId.Should().Be(levelOneSword.Id);
        armedFacts.WieldIntents.Should().ContainSingle(intent => intent.OwnedItemId == levelOneSword.Id);
        var levelOneArmor = state.OwnedItems.Single(item => item.Name == "Chain Mail");
        using (var rejected = await Write(owner, $"/api/characters/{id}/equipment",
                   new EquipCharacterRequest(state.Revision, Guid.NewGuid(), levelOneArmor.Id, null)))
        {
            rejected.StatusCode.Should().Be(HttpStatusCode.Conflict);
            using var problem = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync(testContext.CancellationToken));
            problem.RootElement.GetProperty("code").GetString().Should().Be("character.dependency-unavailable");
        }
        (await ReadStored(id)).Should().Be(armed);

        async Task WieldLevelOne(string? weaponId)
        {
            using var wield = await Write(owner, $"/api/characters/{id}/advancement/wield",
                new FighterWieldEditRequest(state.Revision, pin, Guid.NewGuid(), weaponId, null));
            wield.StatusCode.Should().Be(HttpStatusCode.OK, await wield.Content.ReadAsStringAsync(testContext.CancellationToken));
            state = (await ReadMasteryEnvelope(owner, id)).Build;
            state.SheetReady.Should().BeTrue();
            var review = state.Stages.Single(stage => stage.Id == "review");
            review.State.Should().Be("complete");
            review.Reasons.Should().BeEmpty();
        }

        await WieldLevelOne(null);
        var unarmed = await ReadStored(id);
        var unarmedFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(unarmed.Composition));
        unarmedFacts.WeaponId.Should().BeNull();
        unarmedFacts.WieldIntents.Should().ContainSingle(intent => intent.OwnedItemId == levelOneSword.Id);

        // Hold a real accepted edit after persistence, while its calculation is pending.
        calculation.Pause = true;
        var pendingEdit = Write(owner, $"/api/characters/{id}/details",
            new SaveCharacterDetailsRequest(state.Revision, Guid.NewGuid(), "pending review", null, null, null));
        try
        {
            await calculation.Started.Task.WaitAsync(TimeSpan.FromSeconds(20), testContext.CancellationToken);
            var pending = (await ReadMasteryEnvelope(owner, id)).Build;
            pending.Status.Should().Be("pending");
            pending.SheetReady.Should().BeFalse();
            pending.Sheet.Should().BeNull();
            pending.ReadinessIssues.Should().Contain(reason => reason.Code == "operation.pending");
            var pendingReview = pending.Stages.Single(stage => stage.Id == "review");
            pendingReview.State.Should().Be("unavailable");
            pendingReview.Reasons.Should().Contain(reason => reason.Code == "operation.pending");
        }
        finally
        {
            calculation.Release.TrySetResult();
            using var completed = await pendingEdit;
            completed.StatusCode.Should().Be(HttpStatusCode.OK, await completed.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        state = (await ReadMasteryEnvelope(owner, id)).Build;
        state.Stages.Single(stage => stage.Id == "review").State.Should().Be("complete");
        await WieldLevelOne(levelOneSword.Id);
        var rearmedFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition));
        rearmedFacts.WeaponId.Should().Be(levelOneSword.Id);
        rearmedFacts.WieldIntents.Should().ContainSingle(intent => intent.OwnedItemId == levelOneSword.Id);

        // Simulate each non-ready status on the armed build to retain its independent Ruleset reason.
        try
        {
            foreach (var status in new[] { "pending", "failed" })
            {
                await using var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
                    .CreateDbContextAsync(testContext.CancellationToken);
                var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                    row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
                record.Status = status;
                await context.SaveChangesAsync(testContext.CancellationToken);
                var notReady = (await ReadMasteryEnvelope(owner, id)).Build;
                notReady.SheetReady.Should().BeFalse();
                notReady.Sheet.Should().BeNull();
                var review = notReady.Stages.Single(stage => stage.Id == "review");
                review.State.Should().Be("unavailable");
                review.Reasons.Should().Contain(reason => reason.Code == $"operation.{status}");
                review.Reasons.Should().Contain(reason => reason.Code == "calculation.unresolved"
                    && reason.Subject.Kind == "occurrence" && reason.Subject.Id == "sheet-presentation");
            }
        }
        finally
        {
            await using var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
                .CreateDbContextAsync(testContext.CancellationToken);
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Status = "ready";
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        await WieldLevelOne(null);
        using (var clearLevelOne = await Write(owner, $"/api/characters/{id}/advancement/wield/clear-intent",
                   new FighterClearWieldEditRequest(state.Revision, pin, Guid.NewGuid(), levelOneSword.Id)))
        {
            clearLevelOne.StatusCode.Should().Be(HttpStatusCode.OK, await clearLevelOne.Content.ReadAsStringAsync(testContext.CancellationToken));
        }
        var saved = await ReadStored(id);
        var baselineFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(saved.Composition));
        baselineFacts.WeaponId.Should().BeNull();
        baselineFacts.WieldIntents.Should().BeEmpty();
        var entry = Guid.Parse(baselineFacts.Advancement!.Entries.Single().EntryId);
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
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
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

    [TestMethod]
    [DataRow("1.2.0")]
    [DataRow("1.3.0")]
    public async Task IsolatedWeaponPinClaimsBothPackagesAndRecognizesTypedOwnedWeapons(string version)
    {
        if (version == "1.2.0")
        {
            await _host.DisposeAsync();
            _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: AddWeaponFixture))
            .Build();
        }
        else
        {
            await _host.DisposeAsync();
            _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        }
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = version,
            CharacterElementId = "srd521:character:default", Name = "Weapon fixture"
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
            new() { ["strength"] = 15, ["dexterity"] = 14, ["constitution"] = 13, ["intelligence"] = 8, ["wisdom"] = 10, ["charisma"] = 12 }));
        await Choose("/ability-increases", "srd521:soldier-increases:str-con");
        await Choose("/skills", "srd521:skill:insight", "srd521:skill:survival");
        await Choose("/skillful", "srd521:skill:perception");
        await Choose("/gaming-set", "srd521:gaming-set:dice");
        await Choose("/versatile", "srd521:origin-feat:alert");
        await Choose("/fighting-style", "srd521:fighting-style:defense");
        if (version == "1.3.0")
        {
            await Choose("/masteries", "srd521:mastery:flail", "srd521:mastery:mace", "srd521:mastery:greatclub");
        }
        else
        {
            await Choose("/masteries", "srd521:mastery:greatsword", "srd521:mastery:flail", "srd521:mastery:javelin");
        }

        await Choose("/languages", "srd521:language:dwarvish", "srd521:language:elvish");
        var selections = state.Selections.Where(item => item.Id.EndsWith("/equipment", StringComparison.Ordinal)).ToArray();
        selections.Should().HaveCount(2);
        foreach (var selection in selections)
        {
            var option = selection.Options.Single(item => item.Id.EndsWith(":a", StringComparison.Ordinal));
            state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
                state.Revision, Guid.NewGuid(), selection.Id, [option.Id]));
        }
        foreach (var selection in selections)
        {
            state = await Action(owner, id, "equipment-claims",
                new ClaimCharacterEquipmentRequest(state.Revision, Guid.NewGuid(), selection.Id));
        }

        state.OwnedItems.Single(item => item.Name == "Greatsword").CanWield.Should().BeTrue();
        state.OwnedItems.Single(item => item.Name == "Shortbow").CanWield.Should().BeTrue();
        state.OwnedItems.Single(item => item.Name == "Spear").CanWield.Should().BeTrue();
        state.OwnedItems.Single(item => item.Name == "Arrows").Quantity.Should().Be(20);
        state.OwnedItems.Single(item => item.Name == "Arrows").CanWield.Should().BeFalse();
        var armor = state.OwnedItems.Single(item => item.Name == "Chain Mail");
        var sword = state.OwnedItems.Single(item => item.Name == "Greatsword");
        var spear = state.OwnedItems.Single(item => item.Name == "Spear");
        state = await Action(owner, id, "equipment", new EquipCharacterRequest(
            state.Revision, Guid.NewGuid(), armor.Id, null));
        if (version == "1.3.0")
        {
            var flail = state.OwnedItems.Single(item => item.Name == "Flail");
            var exactPin = new CharacterContentBinding("srd-5.2.1-f05", version, "srd521:character:default");
            foreach (var (item, expectedMastery) in new[] { (spear, (string?)null), (flail, "Sap") })
            {
                using var response = await Write(owner, $"/api/characters/{id}/advancement/wield",
                    new FighterWieldEditRequest(state.Revision, exactPin, Guid.NewGuid(), item.Id, ["left"]));
                response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
                var attacks = json.RootElement.GetProperty("build").GetProperty("sheet").GetProperty("attacks");
                var mastery = attacks[0].GetProperty("mastery");
                if (expectedMastery is null)
                {
                    mastery.ValueKind.Should().Be(JsonValueKind.Null);
                }
                else
                {
                    mastery.GetString().Should().Be(expectedMastery);
                }

                state = (await owner.GetFromJsonAsync<CharacterBuildResponse>($"/api/characters/{id}/build",
                    testContext.CancellationToken))!;
            }
        }
        using (var read = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            read.StatusCode.Should().Be(HttpStatusCode.OK, await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            var offer = json.RootElement.GetProperty("partialResults").GetProperty("wieldOffers").EnumerateArray()
                .Single(item => item.GetProperty("ownedItemId").GetString() == sword.Id);
            offer.GetProperty("state").GetString().Should().Be("available");
            offer.GetProperty("automaticHandIds").GetArrayLength().Should().Be(2);
            var spearOffer = json.RootElement.GetProperty("partialResults").GetProperty("wieldOffers").EnumerateArray()
                .Single(item => item.GetProperty("ownedItemId").GetString() == spear.Id);
            spearOffer.GetProperty("automaticHandIds").ValueKind.Should().Be(JsonValueKind.Null);
            spearOffer.GetProperty("choices").GetArrayLength().Should().Be(3);
        }
        var pin = new CharacterContentBinding("srd-5.2.1-f05", version, "srd521:character:default");
        var beforeRejections = await ReadStored(id);
        foreach (var request in new[]
        {
            new FighterWieldEditRequest(state.Revision, pin, Guid.NewGuid(), "not-an-owned-item", null),
            new FighterWieldEditRequest(state.Revision, pin, Guid.NewGuid(), spear.Id, null),
            new FighterWieldEditRequest(state.Revision, pin, Guid.NewGuid(), sword.Id, ["left"]),
            new FighterWieldEditRequest(state.Revision,
                new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default"),
                Guid.NewGuid(), sword.Id, null)
        })
        {
            using var rejected = await Write(owner, $"/api/characters/{id}/advancement/wield", request);
            rejected.StatusCode.Should().Be(HttpStatusCode.Conflict,
                await rejected.Content.ReadAsStringAsync(testContext.CancellationToken));
        }
        using (var bypass = await Write(owner, $"/api/characters/{id}/equipment",
                   new EquipCharacterRequest(state.Revision, Guid.NewGuid(), armor.Id, sword.Id)))
        {
            bypass.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        (await ReadStored(id)).Should().Be(beforeRejections);
        var wield = new FighterWieldEditRequest(state.Revision, pin, Guid.NewGuid(), sword.Id, null);
        using (var response = await Write(owner, $"/api/characters/{id}/advancement/wield", wield))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            var root = json.RootElement;
            var attack = root.GetProperty("partialResults").GetProperty("weaponAttacks")[0];
            attack.GetProperty("state").GetString().Should().Be("resolved");
            attack.GetProperty("toHit").GetInt32().Should().Be(5);
            attack.GetProperty("damage").GetString().Should().Be("2d6+3 slashing");
            root.GetProperty("partialResults").GetProperty("handIntents").EnumerateArray()
                .Single(item => item.GetProperty("ownedItemId").GetString() == sword.Id)
                .GetProperty("state").GetString().Should().Be("active");
            root.GetProperty("build").GetProperty("sheet").GetProperty("statistics").EnumerateArray()
                .Single(item => item.GetProperty("id").GetString() == "armor-class")
                .GetProperty("value").GetInt32().Should().Be(17);
            var envelope = (await response.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!;
            var composition = new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition);
            var rules = (BuildRules)_host.Services.GetRequiredService<ICharacterBuildPolicyResolver>()
                .Required("DND5E5", pin);
            ValidateEnvelope(envelope, valid: true);
            ValidateEnvelopeSources(envelope, rules, composition, valid: true);
            var partial = envelope.PartialResults;
            ValidateEnvelope(envelope with { PartialResults = partial with
                { WeaponAttacks = null, HandIntents = null, WieldOffers = null } }, valid: false);
            var offer = partial.WieldOffers!.Single(item => item.OwnedItemId == sword.Id);
            DndF05BuildResponse WithOffer(DndWieldOffer changed) => envelope with
            {
                PartialResults = partial with
                {
                    WieldOffers = partial.WieldOffers!.Select(item => item == offer ? changed : item).ToArray()
                }
            };
            ValidateEnvelope(WithOffer(offer with { Choices = null }), valid: false);
            ValidateEnvelope(WithOffer(offer with { OwnedItemId = "forged" }), valid: false);
            ValidateEnvelopeSources(WithOffer(offer with { ElementId = "forged" }), rules, composition, valid: false);
            ValidateEnvelopeSources(envelope with { Build = envelope.Build with
                { Content = envelope.Build.Content with { PackVersion = version == "1.2.0" ? "1.3.0" : "1.2.0" } } },
                rules, composition, valid: false);
            ValidateEnvelope(WithOffer(offer with { Choices = [offer.Choices![0] with { Hands = null! }] }), valid: false);
            ValidateEnvelope(WithOffer(offer with { Choices = [offer.Choices![0] with { Uses = null! }] }), valid: false);
            ValidateEnvelope(WithOffer(offer with { Reasons = null! }), valid: false);
            ValidateEnvelope(envelope with { PartialResults = partial with { WieldOffers = [null!] } }, valid: false);
            ValidateEnvelope(WithOffer(offer with { AutomaticHandIds = null }), valid: false);
            ValidateEnvelope(WithOffer(offer with { State = DndWieldOfferState.Unavailable }), valid: false);
            ValidateEnvelope(WithOffer(offer with { State = DndWieldOfferState.Unresolved }), valid: false);
            var otherOffer = partial.WieldOffers!.Single(item => item.OwnedItemId == spear.Id);
            var unavailable = otherOffer with
            {
                State = DndWieldOfferState.Unavailable,
                Choices = [],
                AutomaticHandIds = null,
                Reasons = [new("wield.context-unavailable", "No compatible hand set.",
                    new("owned-item", spear.Id, null), [])]
            };
            // A structurally valid unavailable offer must not be rejected by the
            // shape validator; the source check still rejects this forged context.
            var unavailableEnvelope = envelope with { PartialResults = partial with
                { WieldOffers = partial.WieldOffers!.Select(item => item == otherOffer ? unavailable : item).ToArray() } };
            ValidateEnvelope(unavailableEnvelope, valid: true);
            ValidateEnvelopeSources(unavailableEnvelope, rules, composition, valid: false);
            var hand = partial.HandIntents!.Single(item => item.OwnedItemId == sword.Id);
            ValidateEnvelope(envelope with { PartialResults = partial with
                { HandIntents = [hand with { State = DndHandState.Invalid, Reasons = [] }] } }, valid: false);
            var attackResult = partial.WeaponAttacks!.Single();
            ValidateEnvelope(envelope with { PartialResults = partial with
                { WeaponAttacks = [attackResult with { Contributions = [] }] } }, valid: false);
            ValidateEnvelope(envelope with { PartialResults = partial with
                { WeaponAttacks = [attackResult with { Contributions = null! }] } }, valid: false);
            ValidateEnvelopeSources(envelope with { PartialResults = partial with
                { WeaponAttacks = [attackResult with { ElementId = "forged" }] } }, rules, composition, valid: false);
            ValidateEnvelopeSources(envelope with { PartialResults = partial with
                { WeaponAttacks = [attackResult with { Contributions = attackResult.Contributions.Select(item =>
                    item.Kind == DndAttackContributionKind.Ability ? item with { Source = "forged" } : item).ToArray() }] } },
                rules, composition, valid: false);
        }
        var afterWield = await ReadStored(id);
        using (var replay = await Write(owner, $"/api/characters/{id}/advancement/wield", wield))
        {
            replay.StatusCode.Should().Be(HttpStatusCode.OK, await replay.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await replay.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("acceptedRevision").GetInt64().Should().Be(afterWield.Revision);
        }
        using (var stale = await Write(owner, $"/api/characters/{id}/advancement/wield",
                   wield with { OperationId = Guid.NewGuid() }))
        {
            stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
            using var json = JsonDocument.Parse(await stale.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("code").GetString().Should().Be("character.stale-revision");
        }
        using (var reuse = await Write(owner, $"/api/characters/{id}/advancement/wield",
                   wield with { HandIds = ["left", "right"] }))
        {
            reuse.StatusCode.Should().Be(HttpStatusCode.Conflict);
            using var json = JsonDocument.Parse(await reuse.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("code").GetString().Should().Be("character.operation-id-reuse");
        }
        using (var other = await SignIn("other"))
        using (var denied = await Write(other, $"/api/characters/{id}/advancement/wield", new { invalid = true }))
        {
            denied.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        using (var duplicate = await Write(owner, $"/api/characters/{id}/advancement/wield",
                   wield with { ExpectedRevision = afterWield.Revision, OperationId = Guid.NewGuid(), HandIds = ["left", "left"] }))
        {
            duplicate.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        (await ReadStored(id)).Should().Be(afterWield);

        var fighterEntry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition(afterWield.Composition))
            .Advancement!.Entries.Single().EntryId);
        using (var level = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(afterWield.Revision, pin, Guid.NewGuid(), fighterEntry, 4,
                       [new(2, FixedGainMethod.Fixed), new(3, FixedGainMethod.Fixed), new(4, FixedGainMethod.Fixed)])))
        {
            level.StatusCode.Should().Be(HttpStatusCode.OK, await level.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var levelRevision = (await ReadStored(id)).Revision;
        var classSelection = FighterChoiceIdentity.Selection(fighterEntry, [_fighter, "class-level:4"], "advancement");
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            levelRevision, Guid.NewGuid(), classSelection, ["srd521:fighting-style:archery"]));
        var bow = state.OwnedItems.Single(item => item.Name == "Shortbow");
        using (var response = await Write(owner, $"/api/characters/{id}/advancement/wield",
                   new FighterWieldEditRequest(state.Revision, pin, Guid.NewGuid(), bow.Id, null)))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            var attack = json.RootElement.GetProperty("partialResults").GetProperty("weaponAttacks")[0];
            attack.GetProperty("state").GetString().Should().Be("resolved");
            attack.GetProperty("toHit").GetInt32().Should().Be(6);
            attack.GetProperty("damage").GetString().Should().Be("1d6+2 piercing");
            attack.GetProperty("contributions").EnumerateArray()
                .Count(item => item.GetProperty("kind").GetString() == "feat"
                    && item.GetProperty("value").GetInt32() == 2).Should().Be(1);
        }
        var afterBow = await ReadStored(id);
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            afterBow.Revision, Guid.NewGuid(), classSelection, []));
        using (var levelSeven = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(state.Revision, pin, Guid.NewGuid(), fighterEntry, 7,
                       [new(5, FixedGainMethod.Fixed), new(6, FixedGainMethod.Fixed), new(7, FixedGainMethod.Fixed)])))
        {
            levelSeven.StatusCode.Should().Be(HttpStatusCode.OK, await levelSeven.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var classThree = FighterChoiceIdentity.Selection(fighterEntry, [_fighter, "class-level:3"], "subclass");
        var styleSeven = FighterChoiceIdentity.Selection(fighterEntry,
            [_fighter, "srd521:subclass:champion", "subclass-level:7"], "fighting-style");
        var seventh = await ReadStored(id);
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            seventh.Revision, Guid.NewGuid(), classThree, ["srd521:subclass:champion"]));
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), styleSeven, ["srd521:fighting-style:archery"]));
        using (var readStyle = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            readStyle.StatusCode.Should().Be(HttpStatusCode.OK, await readStyle.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await readStyle.Content.ReadAsStringAsync(testContext.CancellationToken));
            var attack = json.RootElement.GetProperty("partialResults").GetProperty("weaponAttacks")[0];
            attack.GetProperty("toHit").GetInt32().Should().Be(7);
            var feat = attack.GetProperty("contributions").EnumerateArray()
                .Single(item => item.GetProperty("kind").GetString() == "feat");
            feat.GetProperty("source").GetString().Should().Be(FighterChoiceIdentity.Answer(fighterEntry,
                [_fighter, "srd521:subclass:champion", "subclass-level:7"], "fighting-style",
                "srd521:fighting-style:archery"));
            feat.GetProperty("value").GetInt32().Should().Be(2);
        }
        var afterStyle = await ReadStored(id);
        using (var lower = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(afterStyle.Revision, pin, Guid.NewGuid(), fighterEntry, 4, [])))
        {
            lower.StatusCode.Should().Be(HttpStatusCode.OK, await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var lowered = await ReadStored(id);
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            lowered.Revision, Guid.NewGuid(), classSelection, ["srd521:fighting-style:archery"]));
        var bowSaved = await ReadStored(id);
        var javelin = state.OwnedItems.Single(item => item.Name == "Javelin");
        using (var response = await Write(owner, $"/api/characters/{id}/advancement/wield",
                   new FighterWieldEditRequest(bowSaved.Revision, pin, Guid.NewGuid(), javelin.Id, ["left"])))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            var thrown = json.RootElement.GetProperty("partialResults").GetProperty("weaponAttacks").EnumerateArray()
                .Single(item => item.GetProperty("useId").GetString() == "thrown");
            thrown.GetProperty("state").GetString().Should().Be("resolved");
            thrown.GetProperty("toHit").GetInt32().Should().Be(5);
            thrown.GetProperty("contributions").EnumerateArray()
                .Should().NotContain(item => item.GetProperty("kind").GetString() == "feat");
        }
        var saved = await ReadStored(id);
        using (var oneHand = await Write(owner, $"/api/characters/{id}/advancement/wield",
                   new FighterWieldEditRequest(saved.Revision, pin, Guid.NewGuid(), spear.Id, ["left"])))
        {
            oneHand.StatusCode.Should().Be(HttpStatusCode.OK, await oneHand.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await oneHand.Content.ReadAsStringAsync(testContext.CancellationToken));
            var partial = json.RootElement.GetProperty("partialResults");
            var attacks = partial.GetProperty("weaponAttacks").EnumerateArray().ToArray();
            attacks.Should().HaveCount(2);
            attacks.Should().OnlyContain(attack => attack.GetProperty("damage").GetString() == "1d6+3 piercing"
                && attack.GetProperty("toHit").GetInt32() == 5);
            partial.GetProperty("handIntents").EnumerateArray().Single(item =>
                item.GetProperty("ownedItemId").GetString() == bow.Id).GetProperty("state").GetString().Should().Be("inactive");
        }
        saved = await ReadStored(id);
        using (var twoHands = await Write(owner, $"/api/characters/{id}/advancement/wield",
                   new FighterWieldEditRequest(saved.Revision, pin, Guid.NewGuid(), spear.Id, ["left", "right"])))
        {
            twoHands.StatusCode.Should().Be(HttpStatusCode.OK, await twoHands.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await twoHands.Content.ReadAsStringAsync(testContext.CancellationToken));
            var attacks = json.RootElement.GetProperty("partialResults").GetProperty("weaponAttacks");
            attacks.GetArrayLength().Should().Be(1);
            attacks[0].GetProperty("damage").GetString().Should().Be("1d8+3 piercing");
        }
        saved = await ReadStored(id);
        using (var backToJavelin = await Write(owner, $"/api/characters/{id}/advancement/wield",
                   new FighterWieldEditRequest(saved.Revision, pin, Guid.NewGuid(), javelin.Id, ["left"])))
        {
            backToJavelin.StatusCode.Should().Be(HttpStatusCode.OK, await backToJavelin.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        saved = await ReadStored(id);
        var savedFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(saved.Composition));
        savedFacts.Receipts.Sum(receipt => receipt.Gold).Should().Be(18);
        savedFacts.Receipts.Should().HaveCount(2);
        savedFacts.Receipts.SelectMany(receipt => receipt.Items)
            .Single(item => item.ElementId == "srd521:item:arrows").Quantity.Should().Be(20);
        savedFacts.WieldIntents.Should().HaveCount(version == "1.3.0" ? 5 : 4);
        using (var clear = await Write(owner, $"/api/characters/{id}/advancement/wield/clear-intent",
                   new FighterClearWieldEditRequest(saved.Revision, pin, Guid.NewGuid(), javelin.Id)))
        {
            clear.StatusCode.Should().Be(HttpStatusCode.OK, await clear.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await clear.Content.ReadAsStringAsync(testContext.CancellationToken));
            var attacks = json.RootElement.GetProperty("partialResults").GetProperty("weaponAttacks");
            attacks.EnumerateArray().Should().OnlyContain(attack =>
                attack.GetProperty("state").GetString() == "unresolved"
                && attack.GetProperty("toHit").ValueKind == JsonValueKind.Null);
        }
        var afterClear = await ReadStored(id);
        using (var restore = await Write(owner, $"/api/characters/{id}/advancement/wield",
                   new FighterWieldEditRequest(afterClear.Revision, pin, Guid.NewGuid(), javelin.Id, ["left"])))
        {
            restore.StatusCode.Should().Be(HttpStatusCode.OK, await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        saved = await ReadStored(id);
        foreach (var status in new[] { "pending", "failed" })
        {
            await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
                .CreateDbContextAsync(testContext.CancellationToken))
            {
                var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                    row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
                record.Status = status;
                await context.SaveChangesAsync(testContext.CancellationToken);
            }
            using var response = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            var partial = json.RootElement.GetProperty("partialResults");
            partial.GetProperty("calculationStatus").GetString().Should().Be(status);
            foreach (var name in new[] { "weaponAttacks", "handIntents", "wieldOffers" })
            {
                partial.GetProperty(name).ValueKind.Should().Be(JsonValueKind.Null);
            }

            var envelope = (await response.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!;
            ValidateEnvelope(envelope, valid: true);
            ValidateEnvelope(envelope with { PartialResults = envelope.PartialResults with { WieldOffers = [] } }, valid: false);
        }
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Status = "ready";
            record.SheetRevision = saved.Revision;
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: version == "1.2.0" ? AddWeaponFixture : null))
            .Build();
        using (var reopened = await SignIn("owner"))
        using (var response = await reopened.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("partialResults").GetProperty("handIntents").GetArrayLength()
                .Should().Be(version == "1.3.0" ? 5 : 4);
        }
        (await ReadStored(id)).Should().Be(saved);
        await _host.DisposeAsync();
        _gate = new AcceptanceGate(false);
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: services =>
        {
            if (version == "1.2.0")
            {
                AddWeaponFixture(services);
            }

            services.RemoveAll<ICharacterEditStore>();
            services.AddScoped<ICharacterEditStore>(provider =>
                new GatedStore(ActivatorUtilities.CreateInstance<CharacterEditStore>(provider), _gate));
        }))
            .Build();
        using (var first = await SignIn("owner"))
        using (var second = await SignIn("owner"))
        {
            var left = Write(first, $"/api/characters/{id}/advancement/wield",
                new FighterWieldEditRequest(saved.Revision, pin, Guid.NewGuid(), bow.Id, null));
            var right = Write(second, $"/api/characters/{id}/advancement/wield",
                new FighterWieldEditRequest(saved.Revision, pin, Guid.NewGuid(), sword.Id, null));
            await _gate.BothCandidates.Task.WaitAsync(TimeSpan.FromSeconds(30), testContext.CancellationToken);
            _gate.Release.TrySetResult();
            using var leftResponse = await left;
            using var rightResponse = await right;
            new[] { leftResponse.StatusCode, rightResponse.StatusCode }
                .Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.Conflict]);
            var raced = await ReadStored(id);
            raced.Revision.Should().Be(saved.Revision + 1);
            raced.ReceiptCount.Should().Be(saved.ReceiptCount + 1);
            saved = raced;
        }
        await _host.DisposeAsync();
        // Reopen the exact predecessor or successor pin under the full production catalog.
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        _host.Services.GetRequiredService<CharacterContentCatalog>().AvailableOptions
            .Should().Contain(option => option.Content == pin);
        (await ReadStored(id)).Should().Be(saved);
        using var finalOwner = await SignIn("owner");
        using var reopenedRead = await finalOwner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        reopenedRead.StatusCode.Should().Be(HttpStatusCode.OK, await reopenedRead.Content.ReadAsStringAsync(testContext.CancellationToken));
        using var reopenedJson = JsonDocument.Parse(await reopenedRead.Content.ReadAsStringAsync(testContext.CancellationToken));
        reopenedJson.RootElement.GetProperty("build").GetProperty("content").GetProperty("packVersion").GetString().Should().Be(version);
        (await ReadStored(id)).Should().Be(saved);
        var current = (await finalOwner.GetFromJsonAsync<CharacterBuildResponse>($"/api/characters/{id}/build",
            testContext.CancellationToken))!;
        var species = current.Selections.Single(item => item.Id.EndsWith("/species", StringComparison.Ordinal));
        await Action(finalOwner, id, "choices", new RecordCharacterChoiceRequest(
            current.Revision, Guid.NewGuid(), species.Id, []));
        using var unknownBody = await finalOwner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        unknownBody.StatusCode.Should().Be(HttpStatusCode.OK, await unknownBody.Content.ReadAsStringAsync(testContext.CancellationToken));
        var unknownEnvelope = (await unknownBody.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!;
        unknownEnvelope.PartialResults.WieldOffers.Should().NotBeEmpty()
            .And.OnlyContain(offer => offer.State == DndWieldOfferState.Unresolved
                && offer.Choices == null && offer.Reasons.Count > 0);
        ValidateEnvelope(unknownEnvelope, valid: true);
        // Model a previously owned item that disappeared: no inventory-removal
        // route exists in this fixture, so only the retained fact is seeded.
        var unknownSaved = await ReadStored(id);
        var original = (CharacterComposition)new Ruleset().DeserializePersistedComposition(unknownSaved.Composition);
        var facts = BuildRules.Facts(original);
        var vanished = new CharacterComposition(original.Build,
            new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, facts.Advancement,
                facts.WieldIntents!.Concat([new WieldIntent("removed-owned-item", ["left"])]).ToArray()));
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Composition = JsonSerializer.Serialize(vanished, typeof(CharacterComposition));
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        using var vanishedRead = await finalOwner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        vanishedRead.StatusCode.Should().Be(HttpStatusCode.OK, await vanishedRead.Content.ReadAsStringAsync(testContext.CancellationToken));
        var vanishedEnvelope = (await vanishedRead.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!;
        vanishedEnvelope.PartialResults.HandIntents!.Single(item => item.OwnedItemId == "removed-owned-item")
            .State.Should().Be(DndHandState.Inactive);
        vanishedEnvelope.PartialResults.WieldOffers.Should().NotContain(item => item.OwnedItemId == "removed-owned-item");
        ValidateEnvelope(vanishedEnvelope, valid: true);
    }

    [TestMethod]
    [DataRow("1.2.0")]
    [DataRow("1.3.0")]
    public async Task IsolatedWeaponPinPersistsFixedThresholdCountsAndRecalculatesAfterReopen(string version)
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: version == "1.2.0" ? AddWeaponFixture : null))
            .Build();
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = version,
            CharacterElementId = "srd521:character:default", Name = "Progression fixture"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(0, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        await Action(owner, id, "ability-scores", new AssignCharacterAbilitiesRequest(1, Guid.NewGuid(),
            new Dictionary<string, int> { ["constitution"] = 14 }));
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(2, Guid.NewGuid(), _selection, [_fighter]));
        var pin = new CharacterContentBinding("srd-5.2.1-f05", version, "srd521:character:default");
        var saved = await ReadStored(id);
        var entry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition(saved.Composition))
            .Advancement!.Entries.Single().EntryId);
        using (var initial = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            initial.StatusCode.Should().Be(HttpStatusCode.OK, await initial.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await initial.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("advancement").GetProperty("characterLevel").GetInt32().Should().Be(1);
            json.RootElement.GetProperty("advancement").GetProperty("entries").EnumerateArray().Single()
                .GetProperty("classLevel").GetInt32().Should().Be(1);
            var stats = json.RootElement.GetProperty("partialResults").GetProperty("statistics").EnumerateArray().ToArray();
            stats.Single(value => value.GetProperty("id").GetString() == "hit-points").GetProperty("value").GetInt32().Should().Be(12);
            stats.Single(value => value.GetProperty("id").GetString() == "proficiency-bonus").GetProperty("value").GetInt32().Should().Be(2);
            stats.Single(value => value.GetProperty("id").GetString() == "second-wind-uses").GetProperty("value").GetInt32().Should().Be(2);
            json.RootElement.GetProperty("advancement").GetProperty("gains").GetArrayLength().Should().Be(1);
            json.RootElement.GetProperty("build").GetProperty("selections").EnumerateArray()
                .Single(selection => MatchesMasterySelection(selection.GetProperty("id").GetString()!, "/masteries"))
                .GetProperty("count").GetInt32().Should().Be(3);
        }
        var previousLevel = 1;
        foreach (var (level, hp, proficiency, attacks, surge, indomitable) in new[]
        {
            (2, 20, 2, (int?)null, 1, 0), (3, 28, 2, (int?)null, 1, 0),
            (4, 36, 2, (int?)null, 1, 0), (5, 44, 3, (int?)2, 1, 0),
            (6, 52, 3, (int?)2, 1, 0), (7, 60, 3, (int?)2, 1, 0),
            (8, 68, 3, (int?)2, 1, 0), (9, 76, 4, (int?)2, 1, 1),
            (10, 84, 4, (int?)2, 1, 1), (11, 92, 4, (int?)3, 1, 1),
            (12, 100, 4, (int?)3, 1, 1), (13, 108, 5, (int?)3, 1, 2),
            (14, 116, 5, (int?)3, 1, 2), (15, 124, 5, (int?)3, 1, 2),
            (16, 132, 5, (int?)3, 1, 2), (17, 140, 6, (int?)3, 2, 3),
            (18, 148, 6, (int?)3, 2, 3), (19, 156, 6, (int?)3, 2, 3),
            (20, 164, 6, (int?)4, 2, 3)
        })
        {
            var gains = Enumerable.Range(previousLevel + 1, level - previousLevel)
                .Select(value => new FighterFixedGainRequest(value, FixedGainMethod.Fixed)).ToArray();
            using var response = await Write(owner, $"/api/characters/{id}/advancement",
                new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, level, gains));
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            var stats = json.RootElement.GetProperty("partialResults").GetProperty("statistics").EnumerateArray().ToArray();
            int? Value(string name)
            {
                var match = stats.SingleOrDefault(value => value.GetProperty("id").GetString() == name);
                return match.ValueKind == JsonValueKind.Undefined ? null : match.GetProperty("value").GetInt32();
            }
            Value("hit-points").Should().Be(hp);
            Value("proficiency-bonus").Should().Be(proficiency);
            Value("fighter-attack-action-on-own-turn-attacks").Should().Be(attacks);
            Value("fighter-action-surge-uses").Should().Be(surge);
            Value("fighter-indomitable-uses").Should().Be(indomitable == 0 ? null : indomitable);
            Value("second-wind-uses").Should().Be(level < 4 ? 2 : level < 10 ? 3 : 4);
            json.RootElement.GetProperty("build").GetProperty("selections").EnumerateArray()
                .Single(selection => MatchesMasterySelection(selection.GetProperty("id").GetString()!, "/masteries"))
                .GetProperty("count").GetInt32().Should().Be(level < 4 ? 3 : level < 10 ? 4 : level < 16 ? 5 : 6);
            var advancement = json.RootElement.GetProperty("advancement");
            advancement.GetProperty("characterLevel").GetInt32().Should().Be(level);
            advancement.GetProperty("entries").EnumerateArray().Single().GetProperty("classLevel").GetInt32().Should().Be(level);
            advancement.GetProperty("gains").GetArrayLength().Should().Be(level);
            foreach (var opportunity in new[] { 4, 6, 8, 12, 14, 16, 19 })
            {
                var opportunityId = FighterChoiceIdentity.Selection(entry, [_fighter, $"class-level:{opportunity}"], "advancement");
                var present = json.RootElement.GetProperty("build").GetProperty("selections").EnumerateArray()
                    .Any(selection => selection.GetProperty("id").GetString() == opportunityId);
                present.Should().Be(level >= opportunity, $"level {level} and opportunity {opportunity}");
            }
            using (var read = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
            {
                read.StatusCode.Should().Be(HttpStatusCode.OK, await read.Content.ReadAsStringAsync(testContext.CancellationToken));
                using var reopenedJson = JsonDocument.Parse(await read.Content.ReadAsStringAsync(testContext.CancellationToken));
                reopenedJson.RootElement.GetProperty("build").GetProperty("revision").GetInt64()
                    .Should().Be(json.RootElement.GetProperty("build").GetProperty("revision").GetInt64());
                reopenedJson.RootElement.GetProperty("build").GetProperty("content").GetProperty("packVersion").GetString().Should().Be(version);
                reopenedJson.RootElement.GetProperty("advancement").GetRawText().Should().Be(advancement.GetRawText());
                reopenedJson.RootElement.GetProperty("partialResults").GetProperty("statistics").GetRawText()
                    .Should().Be(json.RootElement.GetProperty("partialResults").GetProperty("statistics").GetRawText());
            }
            var reminders = json.RootElement.GetProperty("partialResults").GetProperty("entries").EnumerateArray()
                .Select(value => value.GetProperty("name").GetString()).ToArray();
            if (version == "1.3.0")
            {
                var entries = json.RootElement.GetProperty("partialResults").GetProperty("entries").EnumerateArray().ToArray();
                var expectations = new (string Name, int Threshold, string[] Fragments)[]
                {
                    ("Action Surge", 2, ["your turn", "Magic action", "once per turn"]),
                    ("Tactical Mind", 2, ["failing an ability check", "1d10", "not expended"]),
                    ("Extra Attack", 5, ["Attack action", "your turn"]),
                    ("Tactical Shift", 5, ["Second Wind", "half your Speed", "without provoking"]),
                    ("Indomitable", 9, ["saving throw", "Fighter level", "must use"]),
                    ("Tactical Master", 9, ["mastery property", "Push, Sap or Slow"]),
                    ("Studied Attacks", 13, ["missing a creature", "Advantage", "end of your next turn"]),
                    ("Improved Critical", 4, ["weapons", "Unarmed Strikes", "19 or 20"]),
                    ("Remarkable Athlete", 4, ["Initiative", "Athletics", "half your Speed"]),
                    ("Additional Fighting Style", 7, ["Fighting Style"]),
                    ("Heroic Warrior", 10, ["combat", "start of your turn", "if you lack it"]),
                    ("Superior Critical", 15, ["weapons", "Unarmed Strikes", "18, 19 or 20"]),
                    ("Survivor", 18, ["Death Saving Throws", "18–20", "1 Hit Point", "Bloodied",
                        "at least 1 Hit Point", "5 + your Constitution modifier"])
                };
                foreach (var (name, threshold, fragments) in expectations)
                {
                    var matching = entries.Where(value => value.GetProperty("name").GetString() == name).ToArray();
                    matching.Should().HaveCount(level >= threshold ? 1 : 0, $"level {level}: {name}");
                    if (matching.Length == 1)
                    {
                        matching[0].GetProperty("state").GetString().Should().Be("resolved");
                        matching[0].GetProperty("sources").GetArrayLength().Should().BeGreaterThan(0);
                        var description = matching[0].GetProperty("description").GetString();
                        foreach (var fragment in fragments)
                        {
                            description.Should().Contain(fragment, $"level {level}: {name}");
                        }
                    }
                }
                var wind = entries.Single(value => value.GetProperty("name").GetString() == "Second Wind");
                wind.GetProperty("description").GetString().Should().Contain("Bonus Action").And.Contain("1d10 + Fighter level");
                wind.GetProperty("usage").GetString().Should().Contain("one after a Short Rest").And.Contain("all after a Long Rest");
            }
            if (level >= 13)
            {
                reminders.Should().Contain("Studied Attacks");
            }
            else
            {
                reminders.Should().NotContain("Studied Attacks");
            }
            if (level >= 7)
            {
                reminders.Should().Contain(["Improved Critical", "Remarkable Athlete",
                    "Additional Fighting Style"]);
                if (level >= 10)
                {
                    reminders.Should().Contain("Heroic Warrior");
                    var archery = json.RootElement.GetProperty("partialResults").GetProperty("entries").EnumerateArray()
                        .Single(value => value.GetProperty("name").GetString() == "Archery");
                    archery.GetProperty("state").GetString().Should().Be("resolved");
                    archery.GetProperty("sources").GetArrayLength().Should().Be(1);
                }
                if (level >= 15)
                {
                    reminders.Should().Contain("Superior Critical");
                }
                if (level >= 18)
                {
                    var survivor = json.RootElement.GetProperty("partialResults").GetProperty("entries").EnumerateArray()
                        .Single(value => value.GetProperty("name").GetString() == "Survivor");
                    if (version == "1.2.0")
                    {
                        survivor.GetProperty("state").GetString().Should().Be("unresolved");
                        survivor.GetProperty("description").ValueKind.Should().Be(JsonValueKind.Null);
                        survivor.GetProperty("issues").GetArrayLength().Should().BeGreaterThan(0);
                    }
                    else
                    {
                        survivor.GetProperty("state").GetString().Should().Be("resolved");
                        survivor.GetProperty("description").GetString().Should().Contain("18").And.Contain("1 Hit Point");
                    }
                }
            }
            saved = await ReadStored(id);
            if (level == 3)
            {
                var selection = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:3"], "subclass");
                json.RootElement.GetProperty("build").GetProperty("selections").EnumerateArray()
                    .Single(item => item.GetProperty("id").GetString() == selection)
                    .GetProperty("options").EnumerateArray().Select(option => option.GetProperty("id").GetString())
                    .Should().Equal("srd521:subclass:champion");
                var chosen = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
                    saved.Revision, Guid.NewGuid(), selection, ["srd521:subclass:champion"]));
                chosen.Selections.Single(item => item.Id == selection).RecordedAnswers
                    .Single().State.Should().Be("active");
                saved = await ReadStored(id);
                using var championRead = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
                championRead.StatusCode.Should().Be(HttpStatusCode.OK, await championRead.Content.ReadAsStringAsync(testContext.CancellationToken));
                using var championJson = JsonDocument.Parse(await championRead.Content.ReadAsStringAsync(testContext.CancellationToken));
                var championNames = championJson.RootElement.GetProperty("partialResults").GetProperty("entries").EnumerateArray()
                    .Select(value => value.GetProperty("name").GetString()).ToArray();
                championNames.Should().Contain(["Improved Critical", "Remarkable Athlete"])
                    .And.NotContain("Additional Fighting Style");
            }
            if (level == 7)
            {
                var selection = FighterChoiceIdentity.Selection(entry,
                    [_fighter, "srd521:subclass:champion", "subclass-level:7"], "fighting-style");
                var chosen = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
                    saved.Revision, Guid.NewGuid(), selection, ["srd521:fighting-style:archery"]));
                chosen.Selections.Single(item => item.Id == selection).RecordedAnswers
                    .Single().State.Should().Be("active");
                saved = await ReadStored(id);
            }
            if (version == "1.3.0" && level == 17)
            {
                var selection = json.RootElement.GetProperty("build").GetProperty("selections").EnumerateArray()
                    .Single(item => MatchesMasterySelection(item.GetProperty("id").GetString()!, "/masteries"))
                    .GetProperty("id").GetString()!;
                var chosen = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
                    saved.Revision, Guid.NewGuid(), selection,
                    ["srd521:mastery:greatclub", "srd521:mastery:flail", "srd521:mastery:spear",
                     "srd521:mastery:greatsword", "srd521:mastery:javelin", "srd521:mastery:shortbow"]));
                chosen.Selections.Single(item => item.Id == selection).RecordedAnswers
                    .Should().HaveCount(6).And.OnlyContain(answer => answer.State == "active");
                chosen.OwnedItems.Should().NotContain(item => item.Name == "Greatclub");
                saved = await ReadStored(id);
            }
            previousLevel = level;
        }
        var originalGains = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(saved.Composition))
            .Advancement!.HitPointGains.ToArray();
        originalGains.Should().HaveCount(20);
        originalGains.Should().OnlyContain(gain => gain.ConstitutionModifierAtGain == 2);
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: version == "1.2.0" ? AddWeaponFixture : null))
            .Build();
        using var reopened = await SignIn("owner");
        using (var read = await reopened.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            read.StatusCode.Should().Be(HttpStatusCode.OK, await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("partialResults").GetProperty("statistics").EnumerateArray()
                .Single(value => value.GetProperty("id").GetString() == "hit-points").GetProperty("value").GetInt32().Should().Be(164);
        }
        using (var lower = await Write(reopened, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 2, [])))
        {
            lower.StatusCode.Should().Be(HttpStatusCode.OK, await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("partialResults").GetProperty("statistics").EnumerateArray()
                .Single(value => value.GetProperty("id").GetString() == "hit-points").GetProperty("value").GetInt32().Should().Be(20);
            json.RootElement.GetProperty("partialResults").GetProperty("entries").EnumerateArray()
                .Should().NotContain(value => value.GetProperty("name").GetString() == "Studied Attacks"
                    || value.GetProperty("name").GetString() == "Improved Critical"
                    || value.GetProperty("name").GetString() == "Archery");
            json.RootElement.GetProperty("build").GetProperty("retainedAnswers").EnumerateArray()
                .Single(value => value.GetProperty("answerId").GetString() == "srd521:subclass:champion")
                .GetProperty("state").GetString().Should().Be("dormant");
            json.RootElement.GetProperty("build").GetProperty("retainedAnswers").EnumerateArray()
                .Single(value => value.GetProperty("answerId").GetString() == "srd521:fighting-style:archery")
                .GetProperty("state").GetString().Should().Be("dormant");
        }
        saved = await ReadStored(id);
        using (var restore = await Write(reopened, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 20, [])))
        {
            restore.StatusCode.Should().Be(HttpStatusCode.OK, await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("retainedAnswers").EnumerateArray()
                .Single(value => value.GetProperty("answerId").GetString() == "srd521:subclass:champion")
                .GetProperty("state").GetString().Should().Be("active");
            json.RootElement.GetProperty("build").GetProperty("retainedAnswers").EnumerateArray()
                .Single(value => value.GetProperty("answerId").GetString() == "srd521:fighting-style:archery")
                .GetProperty("state").GetString().Should().Be("active");
        }
        saved = await ReadStored(id);
        BuildRules.Facts(new Ruleset().DeserializePersistedComposition(saved.Composition)).Advancement!.HitPointGains
            .Should().Equal(originalGains);
        await Action(reopened, id, "ability-scores", new AssignCharacterAbilitiesRequest(saved.Revision, Guid.NewGuid(),
            new Dictionary<string, int> { ["constitution"] = 16 }));
        using var current = await reopened.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        using var currentJson = JsonDocument.Parse(await current.Content.ReadAsStringAsync(testContext.CancellationToken));
        currentJson.RootElement.GetProperty("partialResults").GetProperty("statistics").EnumerateArray()
            .Single(value => value.GetProperty("id").GetString() == "hit-points").GetProperty("value").GetInt32().Should().Be(184);
        BuildRules.Facts(new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition))
            .Advancement!.HitPointGains.Should().Equal(originalGains);
    }

    [TestMethod]
    [DataRow("1.2.0")]
    [DataRow("1.3.0")]
    public async Task TwoWeaponStartingStyleIsRejectedAsUnsupported(string version)
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: version == "1.2.0" ? AddWeaponFixture : null))
            .Build();
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = version,
            CharacterElementId = "srd521:character:default", Name = "Style pin"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        var state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var selection = state.Selections.Single(item => item.Id.EndsWith("/fighting-style", StringComparison.Ordinal)).Id;
        const string feat = "srd521:fighting-style:two-weapon-fighting";
        using (var read = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            read.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = JsonDocument.Parse(await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            var support = json.RootElement.GetProperty("choiceAnnotations").GetProperty("selections").EnumerateArray()
                .Single(item => item.GetProperty("selectionId").GetString() == selection)
                .GetProperty("optionSupports").EnumerateArray().Single(item => item.GetProperty("optionId").GetString() == feat)
                .GetProperty("implementationSupport");
            support.GetProperty("state").GetString().Should().Be("unsupported");
            support.GetProperty("reasons").EnumerateArray().Should().ContainSingle(reason =>
                reason.GetProperty("code").GetString() == "feat.light-weapon-damage-unavailable"
                && reason.GetProperty("message").GetString()!.Contains("Light-weapon extra-damage"));
            json.RootElement.GetProperty("partialResults").GetProperty("entries").EnumerateArray()
                .Should().NotContain(item => item.GetProperty("name").GetString() == "Two-Weapon Fighting");
        }
        var before = await ReadStored(id);
        var request = new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), selection, [feat]);
        using (var choose = await Write(owner, $"/api/characters/{id}/choices", request))
        {
            choose.StatusCode.Should().Be(HttpStatusCode.Conflict,
                await choose.Content.ReadAsStringAsync(testContext.CancellationToken));
        }
        (await ReadStored(id)).Should().Be(before);
        var supported = await Action(owner, id, "choices",
            new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), selection, ["srd521:fighting-style:defense"]));
        supported.AcceptedRevision.Should().Be(state.Revision + 1);
    }

    [TestMethod]
    public async Task TwoWeaponClassChoiceIsRejectedWithoutChangingTheSupportedWeaponJourney()
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = "1.3.0",
            CharacterElementId = "srd521:character:default", Name = "Conditional style"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        var state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var species = state.Selections.Single(item => item.Id.EndsWith("/species", StringComparison.Ordinal)).Id;
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(),
            species, ["srd521:species:human"]));
        state = await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(state.Revision, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        state = await Action(owner, id, "ability-scores", new AssignCharacterAbilitiesRequest(state.Revision, Guid.NewGuid(),
            new() { ["strength"] = 16, ["dexterity"] = 14, ["constitution"] = 14 }));
        var initialStyle = state.Selections.Single(item => item.Id.EndsWith("/fighting-style", StringComparison.Ordinal)).Id;
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(),
            initialStyle, ["srd521:fighting-style:defense"]));
        var equipment = state.Selections.Single(item => item.Id.EndsWith("/equipment", StringComparison.Ordinal));
        var package = equipment.Options.Single(item => item.Id.EndsWith(":a", StringComparison.Ordinal));
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(),
            equipment.Id, [package.Id]));
        state = await Action(owner, id, "equipment-claims",
            new ClaimCharacterEquipmentRequest(state.Revision, Guid.NewGuid(), equipment.Id));
        var sword = state.OwnedItems.Single(item => item.Name == "Greatsword");
        var pin = new CharacterContentBinding("srd-5.2.1-f05", "1.3.0", "srd521:character:default");
        using (var wield = await Write(owner, $"/api/characters/{id}/advancement/wield",
                   new FighterWieldEditRequest(state.Revision, pin, Guid.NewGuid(), sword.Id, null)))
        {
            wield.StatusCode.Should().Be(HttpStatusCode.OK, await wield.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var saved = await ReadStored(id);
        var entry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition(saved.Composition))
            .Advancement!.Entries.Single().EntryId);
        using (var level = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 4,
                       Enumerable.Range(2, 3).Select(value => new FighterFixedGainRequest(value, FixedGainMethod.Fixed)).ToArray())))
        {
            level.StatusCode.Should().Be(HttpStatusCode.OK, await level.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        saved = await ReadStored(id);
        var selection = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:4"], "advancement");
        const string feat = "srd521:fighting-style:two-weapon-fighting";
        using (var read = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            read.StatusCode.Should().Be(HttpStatusCode.OK, await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            var support = json.RootElement.GetProperty("choiceAnnotations").GetProperty("selections").EnumerateArray()
                .Single(item => item.GetProperty("selectionId").GetString() == selection)
                .GetProperty("optionSupports").EnumerateArray().Single(item => item.GetProperty("optionId").GetString() == feat)
                .GetProperty("implementationSupport");
            support.GetProperty("state").GetString().Should().Be("unsupported");
            support.GetProperty("reasons").EnumerateArray().Should().ContainSingle(reason =>
                reason.GetProperty("message").GetString()!.Contains("Light-weapon extra-damage"));
        }
        var request = new RecordCharacterChoiceRequest(saved.Revision, Guid.NewGuid(), selection, [feat]);
        using (var choose = await Write(owner, $"/api/characters/{id}/choices", request))
        {
            choose.StatusCode.Should().Be(HttpStatusCode.Conflict, await choose.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        (await ReadStored(id)).Should().Be(saved);
        const string supportedFeat = "srd521:fighting-style:archery";
        request = request with { OperationId = Guid.NewGuid(), Answers = [supportedFeat] };
        using (var choose = await Write(owner, $"/api/characters/{id}/choices", request))
        {
            choose.StatusCode.Should().Be(HttpStatusCode.OK, await choose.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        saved = await ReadStored(id);

        async Task AssertCurrent(HttpClient client)
        {
            using var read = await client.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
            read.StatusCode.Should().Be(HttpStatusCode.OK, await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            var root = json.RootElement;
            root.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(saved.Revision);
            root.GetProperty("build").GetProperty("status").GetString().Should().Be("ready");
            root.GetProperty("build").GetProperty("sheetReady").GetBoolean().Should().BeFalse();
            root.GetProperty("build").GetProperty("sheet").ValueKind.Should().Be(JsonValueKind.Null);
            root.GetProperty("build").GetProperty("retainedAnswers").EnumerateArray()
                .Single(item => item.GetProperty("answerId").GetString() == supportedFeat)
                .GetProperty("state").GetString().Should().Be("active");
            var partial = root.GetProperty("partialResults");
            partial.GetProperty("calculationRevision").GetInt64().Should().Be(saved.Revision);
            partial.GetProperty("entries").EnumerateArray()
                .Should().NotContain(item => item.GetProperty("name").GetString() == "Two-Weapon Fighting");
            var attacks = partial.GetProperty("weaponAttacks").EnumerateArray().ToArray();
            attacks.Should().ContainSingle();
            attacks[0].GetProperty("state").GetString().Should().Be("resolved");
            attacks[0].GetProperty("damage").GetString().Should().Be("2d6+3 slashing");
            attacks[0].GetProperty("contributions").EnumerateArray()
                .Should().NotContain(item => item.GetProperty("kind").GetString() == "feat");
        }

        await AssertCurrent(owner);
        using (var replay = await Write(owner, $"/api/characters/{id}/choices", request))
        {
            replay.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        using (var other = await SignIn("other"))
        using (var denied = await other.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            denied.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        (await ReadStored(id)).Should().Be(saved);
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        await AssertCurrent(reopened);
        using (var lower = await Write(reopened, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 3, [])))
        {
            lower.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = JsonDocument.Parse(await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("retainedAnswers").EnumerateArray()
                .Single(item => item.GetProperty("answerId").GetString() == supportedFeat)
                .GetProperty("state").GetString().Should().Be("dormant");
            json.RootElement.GetProperty("partialResults").GetProperty("entries").EnumerateArray()
                .Should().NotContain(item => item.GetProperty("name").GetString() == "Two-Weapon Fighting");
            json.RootElement.GetProperty("build").GetProperty("readinessIssues").EnumerateArray()
                .Should().NotContain(issue => issue.GetProperty("code").GetString() == "feat.light-weapon-damage-unavailable");
        }
        saved = await ReadStored(id);
        using (var restore = await Write(reopened, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 4, [])))
        {
            restore.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        saved = await ReadStored(id);
        await AssertCurrent(reopened);
    }

    [TestMethod]
    [DataRow("1.2.0")]
    [DataRow("1.3.0")]
    public async Task IsolatedWeaponPinPersistsConditionalClassFeatRemindersWithoutDormantEffects(string version)
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: version == "1.2.0" ? AddWeaponFixture : null))
            .Build();
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = version,
            CharacterElementId = "srd521:character:default", Name = "Conditional feat fixture"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var pin = new CharacterContentBinding("srd-5.2.1-f05", version, "srd521:character:default");
        var saved = await ReadStored(id);
        var entry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition(saved.Composition))
            .Advancement!.Entries.Single().EntryId);
        using (var level = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 7,
                       Enumerable.Range(2, 6).Select(value => new FighterFixedGainRequest(value, FixedGainMethod.Fixed)).ToArray())))
        {
            level.StatusCode.Should().Be(HttpStatusCode.OK, await level.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        saved = await ReadStored(id);
        var subclass = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:3"], "subclass");
        var fourth = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:4"], "advancement");
        var style = FighterChoiceIdentity.Selection(entry,
            [_fighter, "srd521:subclass:champion", "subclass-level:7"], "fighting-style");
        var selected = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            saved.Revision, Guid.NewGuid(), subclass, ["srd521:subclass:champion"]));
        selected = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            selected.Revision, Guid.NewGuid(), fourth, ["srd521:origin-feat:savage-attacker"]));
        selected = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            selected.Revision, Guid.NewGuid(), style, ["srd521:fighting-style:great-weapon-fighting"]));
        saved = await ReadStored(id);
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: version == "1.2.0" ? AddWeaponFixture : null))
            .Build();
        using var reopened = await SignIn("owner");
        using (var read = await reopened.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            read.StatusCode.Should().Be(HttpStatusCode.OK, await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            var entries = json.RootElement.GetProperty("partialResults").GetProperty("entries").EnumerateArray().ToArray();
            var savage = entries.Single(value => value.GetProperty("name").GetString() == "Savage Attacker");
            savage.GetProperty("state").GetString().Should().Be("resolved");
            savage.GetProperty("description").GetString().Should().Contain("Once per turn");
            savage.GetProperty("sources")[0].GetString().Should().Be(
                FighterChoiceIdentity.Answer(entry, [_fighter, "class-level:4"], "advancement", "srd521:origin-feat:savage-attacker"));
            var greatWeapon = entries.Single(value => value.GetProperty("name").GetString() == "Great Weapon Fighting");
            greatWeapon.GetProperty("state").GetString().Should().Be("resolved");
            greatWeapon.GetProperty("description").GetString().Should().Contain("two hands");
        }
        using (var lower = await Write(reopened, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 3, [])))
        {
            lower.StatusCode.Should().Be(HttpStatusCode.OK, await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("partialResults").GetProperty("entries").EnumerateArray()
                .Should().NotContain(value => value.GetProperty("name").GetString() == "Savage Attacker"
                    || value.GetProperty("name").GetString() == "Great Weapon Fighting");
        }
        saved = await ReadStored(id);
        using var restore = await Write(reopened, $"/api/characters/{id}/advancement",
            new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 7, []));
        restore.StatusCode.Should().Be(HttpStatusCode.OK, await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
        using var restored = JsonDocument.Parse(await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
        var names = restored.RootElement.GetProperty("partialResults").GetProperty("entries").EnumerateArray()
            .Select(value => value.GetProperty("name").GetString()).ToArray();
        names.Should().Contain(["Savage Attacker", "Great Weapon Fighting"]);
    }

    [TestMethod]
    [DataRow("1.2.0")]
    [DataRow("1.3.0")]
    public async Task IsolatedWeaponPinPersistsQualifiedClassStatisticsAndRepeatedSkilledChoices(string version)
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: version == "1.2.0" ? AddWeaponFixture : null))
            .Build();
        using var owner = await SignIn("owner");
        using var other = await SignIn("other");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = version,
            CharacterElementId = "srd521:character:default", Name = "Class feat fixture"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        var state = await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(0, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        state = await Action(owner, id, "ability-scores", new AssignCharacterAbilitiesRequest(state.Revision, Guid.NewGuid(),
            new Dictionary<string, int> { ["dexterity"] = 12 }));
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), _selection, [_fighter]));
        var pin = new CharacterContentBinding("srd-5.2.1-f05", version, "srd521:character:default");
        var saved = await ReadStored(id);
        var entry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition(saved.Composition))
            .Advancement!.Entries.Single().EntryId);
        using (var level = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 12,
                       Enumerable.Range(2, 11).Select(value => new FighterFixedGainRequest(value, FixedGainMethod.Fixed)).ToArray())))
        {
            level.StatusCode.Should().Be(HttpStatusCode.OK, await level.Content.ReadAsStringAsync(testContext.CancellationToken));
        }
        saved = await ReadStored(id);
        var revision = saved.Revision;
        foreach (var (level, feat) in new[]
        {
            (4, "srd521:origin-feat:alert"), (6, "srd521:fighting-style:defense"),
            (8, "srd521:origin-feat:skilled"), (12, "srd521:origin-feat:skilled")
        })
        {
            var selection = FighterChoiceIdentity.Selection(entry, [_fighter, $"class-level:{level}"], "advancement");
            state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(revision, Guid.NewGuid(), selection, [feat]));
            state.Selections.Single(item => item.Id == selection).RecordedAnswers.Single().State.Should().Be("active");
            revision = state.Revision;
        }
        var eighthSource = FighterChoiceIdentity.Answer(entry, [_fighter, "class-level:8"], "advancement", "srd521:origin-feat:skilled");
        var twelfthSource = FighterChoiceIdentity.Answer(entry, [_fighter, "class-level:12"], "advancement", "srd521:origin-feat:skilled");
        var firstChild = state.Selections.Single(item => item.OriginId == eighthSource).Id;
        var secondChild = state.Selections.Single(item => item.OriginId == twelfthSource).Id;
        firstChild.Should().NotBe(secondChild);
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), firstChild,
            ["srd521:skill:athletics", "srd521:skill:perception", "srd521:gaming-set:dice"]));
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), secondChild,
            ["srd521:skill:athletics", "srd521:skill:survival", "srd521:gaming-set:dice"]));
        var equipment = $"{_selection}/{_fighter}/equipment";
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), equipment,
            ["srd521:fighter-package:a"]));
        state = await Action(owner, id, "equipment-claims",
            new ClaimCharacterEquipmentRequest(state.Revision, Guid.NewGuid(), equipment));
        var armor = state.OwnedItems.Single(item => item.Name == "Chain Mail");
        state = await Action(owner, id, "equipment", new EquipCharacterRequest(state.Revision, Guid.NewGuid(), armor.Id, null));
        saved = await ReadStored(id);
        using (var denied = await other.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            denied.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        using (var stale = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(saved.Revision - 1, pin, Guid.NewGuid(), entry, 6, [])))
        {
            stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        (await ReadStored(id)).Should().Be(saved);
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: version == "1.2.0" ? AddWeaponFixture : null))
            .Build();
        using var reopened = await SignIn("owner");
        using (var read = await reopened.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            read.StatusCode.Should().Be(HttpStatusCode.OK, await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            var partial = json.RootElement.GetProperty("partialResults");
            var stats = partial.GetProperty("statistics").EnumerateArray().ToArray();
            stats.Single(value => value.GetProperty("id").GetString() == "initiative").GetProperty("value").GetInt32().Should().Be(5);
            stats.Single(value => value.GetProperty("id").GetString() == "armor-class").GetProperty("value").GetInt32().Should().Be(17);
            var dice = partial.GetProperty("entries").EnumerateArray()
                .Single(value => value.GetProperty("name").GetString() == "Dice" && value.GetProperty("description").GetString() == "Tool proficiency");
            dice.GetProperty("sources").GetArrayLength().Should().Be(2);
            var selections = json.RootElement.GetProperty("build").GetProperty("selections").EnumerateArray().ToArray();
            selections.Single(item => item.GetProperty("id").GetString() == firstChild).GetProperty("answers").GetArrayLength().Should().Be(3);
            selections.Single(item => item.GetProperty("id").GetString() == secondChild).GetProperty("answers").GetArrayLength().Should().Be(3);
        }
        using (var lower = await Write(reopened, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 6, [])))
        {
            lower.StatusCode.Should().Be(HttpStatusCode.OK, await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("retainedAnswers").EnumerateArray()
                .Where(answer => answer.GetProperty("decisionId").GetString() == firstChild
                    || answer.GetProperty("decisionId").GetString() == secondChild)
                .Should().HaveCount(6).And.OnlyContain(answer => answer.GetProperty("state").GetString() == "dormant");
            json.RootElement.GetProperty("partialResults").GetProperty("entries").EnumerateArray()
                .Should().NotContain(value => value.GetProperty("name").GetString() == "Dice");
        }
        saved = await ReadStored(id);
        var restoreRequest = new FighterAdvancementEditRequest(saved.Revision, pin, Guid.NewGuid(), entry, 12, []);
        using (var restore = await Write(reopened, $"/api/characters/{id}/advancement", restoreRequest))
        {
            restore.StatusCode.Should().Be(HttpStatusCode.OK, await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
            var dice = json.RootElement.GetProperty("partialResults").GetProperty("entries").EnumerateArray()
                .Single(value => value.GetProperty("name").GetString() == "Dice" && value.GetProperty("description").GetString() == "Tool proficiency");
            dice.GetProperty("sources").GetArrayLength().Should().Be(2);
        }
        var restored = await ReadStored(id);
        using var replay = await Write(reopened, $"/api/characters/{id}/advancement", restoreRequest);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadStored(id)).Should().Be(restored);
    }

    [TestMethod]
    public async Task FixedLevelReplayReturnsCurrentEnvelopeAndOriginalReceiptAfterRestart()
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = "1.3.0",
            CharacterElementId = "srd521:character:default", Name = "Replay current"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var entry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition))
            .Advancement!.Entries.Single().EntryId);
        var pin = new CharacterContentBinding("srd-5.2.1-f05", "1.3.0", "srd521:character:default");
        var advance = new FighterAdvancementEditRequest(1, pin, Guid.NewGuid(), entry, 3,
            [new(2, FixedGainMethod.Fixed), new(3, FixedGainMethod.Fixed)]);
        using (var accepted = await Write(owner, $"/api/characters/{id}/advancement", advance))
        {
            accepted.StatusCode.Should().Be(HttpStatusCode.OK, await accepted.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await accepted.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("acceptedRevision").GetInt64().Should().Be(2);
            json.RootElement.GetProperty("advancement").GetProperty("characterLevel").GetInt32().Should().Be(3);
        }
        var lowerRequest = new FighterAdvancementEditRequest(2, pin, Guid.NewGuid(), entry, 1, []);
        using (var lower = await Write(owner, $"/api/characters/{id}/advancement", lowerRequest))
        {
            lower.StatusCode.Should().Be(HttpStatusCode.OK, await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var saved = await ReadStored(id);
        saved.Revision.Should().Be(3);

        async Task AssertReplay(HttpClient client)
        {
            using var current = await client.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
            current.StatusCode.Should().Be(HttpStatusCode.OK);
            using var currentJson = JsonDocument.Parse(await current.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var replay = await Write(client, $"/api/characters/{id}/advancement", advance);
            replay.StatusCode.Should().Be(HttpStatusCode.OK, await replay.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await replay.Content.ReadAsStringAsync(testContext.CancellationToken));
            var root = json.RootElement;
            root.GetProperty("build").GetProperty("acceptedRevision").GetInt64().Should().Be(2);
            root.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(3);
            root.GetProperty("advancement").GetProperty("characterLevel").GetInt32().Should().Be(1);
            root.GetProperty("advancement").GetProperty("gains").EnumerateArray()
                .Count(gain => gain.GetProperty("activity").GetString() == "dormant").Should().Be(2);
            root.GetProperty("partialResults").GetProperty("calculationRevision").GetInt64().Should().Be(3);
            root.GetProperty("partialResults").GetProperty("calculationStatus").GetString().Should().Be("ready");
            foreach (var section in new[] { "advancement", "partialResults", "choiceAnnotations",
                         "numericDecisions", "historicalClassChoices" })
            {
                root.GetProperty(section).GetRawText().Should().Be(currentJson.RootElement.GetProperty(section).GetRawText(), section);
            }

            (await ReadStored(id)).Should().Be(saved);
        }

        await AssertReplay(owner);
        foreach (var status in new[] { "pending", "failed" })
        {
            await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
                .CreateDbContextAsync(testContext.CancellationToken))
            {
                var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                    row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
                record.Status = status;
                record.SheetRevision = 2; // deliberately stale accepted-revision cache marker
                await context.SaveChangesAsync(testContext.CancellationToken);
            }
            var before = await ReadStored(id);
            using var replay = await Write(owner, $"/api/characters/{id}/advancement", advance);
            replay.StatusCode.Should().Be(HttpStatusCode.OK, await replay.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await replay.Content.ReadAsStringAsync(testContext.CancellationToken));
            var root = json.RootElement;
            root.GetProperty("build").GetProperty("acceptedRevision").GetInt64().Should().Be(2);
            root.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(3);
            root.GetProperty("build").GetProperty("sheet").ValueKind.Should().Be(JsonValueKind.Null);
            root.GetProperty("partialResults").GetProperty("calculationRevision").GetInt64().Should().Be(3);
            root.GetProperty("partialResults").GetProperty("calculationStatus").GetString().Should().Be(status);
            root.GetProperty("partialResults").GetProperty("statistics").ValueKind.Should().Be(JsonValueKind.Null);
            root.GetProperty("partialResults").GetProperty("entries").ValueKind.Should().Be(JsonValueKind.Null);
            foreach (var field in new[] { "weaponAttacks", "handIntents", "wieldOffers" })
            {
                root.GetProperty("partialResults").GetProperty(field).ValueKind.Should().Be(JsonValueKind.Null);
            }

            foreach (var gain in root.GetProperty("advancement").GetProperty("gains").EnumerateArray())
            {
                gain.GetProperty("currentContribution").ValueKind.Should().Be(JsonValueKind.Null);
            }

            (await ReadStored(id)).Should().Be(before);
        }
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Status = "ready";
            record.SheetRevision = 3;
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        (await ReadStored(id)).Should().Be(saved);
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        await AssertReplay(reopened);

        // Simulate process interruption after the real level edit's atomic accept:
        // retain its actual receipt/fingerprint/facts, but leave processing pending.
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var characterId = new CharacterId(id);
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == characterId, testContext.CancellationToken);
            var operation = await context.Set<CharacterEditOperationRecord>().SingleAsync(
                row => row.CharacterId == characterId && row.OperationId == lowerRequest.OperationId,
                testContext.CancellationToken);
            record.Status = "pending";
            record.SheetRevision = 2;
            operation.Status = "pending";
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var recoveredOwner = await SignIn("owner");
        using (var recovered = await recoveredOwner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            recovered.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = JsonDocument.Parse(await recovered.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(3);
            json.RootElement.GetProperty("build").GetProperty("status").GetString().Should().Be("failed");
            json.RootElement.GetProperty("build").GetProperty("sheet").ValueKind.Should().Be(JsonValueKind.Null);
            json.RootElement.GetProperty("partialResults").GetProperty("calculationRevision").GetInt64().Should().Be(3);
            json.RootElement.GetProperty("partialResults").GetProperty("calculationStatus").GetString().Should().Be("failed");
            json.RootElement.GetProperty("partialResults").GetProperty("statistics").ValueKind.Should().Be(JsonValueKind.Null);
            json.RootElement.GetProperty("advancement").GetProperty("characterLevel").GetInt32().Should().Be(1);
        }
        var afterRecovery = await ReadStored(id);
        afterRecovery.Composition.Should().Be(saved.Composition);
        afterRecovery.ReceiptCount.Should().Be(saved.ReceiptCount);
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var characterId = new CharacterId(id);
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == characterId, testContext.CancellationToken);
            var operation = await context.Set<CharacterEditOperationRecord>().SingleAsync(
                row => row.CharacterId == characterId && row.OperationId == lowerRequest.OperationId,
                testContext.CancellationToken);
            record.Status.Should().Be("failed");
            record.Sheet.Should().BeNull();
            record.SheetRevision.Should().BeNull();
            operation.Status.Should().Be("failed");
            operation.Failure.Should().NotBeNullOrWhiteSpace();
        }
        using (var replay = await Write(recoveredOwner, $"/api/characters/{id}/advancement", advance))
        {
            replay.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = JsonDocument.Parse(await replay.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("acceptedRevision").GetInt64().Should().Be(2);
            json.RootElement.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(3);
            json.RootElement.GetProperty("partialResults").GetProperty("calculationStatus").GetString().Should().Be("failed");
            json.RootElement.GetProperty("partialResults").GetProperty("entries").ValueKind.Should().Be(JsonValueKind.Null);
        }
        using (var interruptedReplay = await Write(recoveredOwner, $"/api/characters/{id}/advancement", lowerRequest))
        {
            interruptedReplay.StatusCode.Should().Be(HttpStatusCode.OK);
            using var json = JsonDocument.Parse(await interruptedReplay.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("acceptedRevision").GetInt64().Should().Be(3);
            json.RootElement.GetProperty("partialResults").GetProperty("calculationStatus").GetString().Should().Be("failed");
        }
        (await ReadStored(id)).Should().Be(afterRecovery);
    }

    [TestMethod]
    public async Task AdvancementBuildAndFixedLevelHttpJourneyUsesCurrentOwnedSnapshotAndReceipt()
    {
        using var owner = await SignIn("owner");
        using var other = await SignIn("other");
        var id = await CreateSuccessor(owner);
        var oldId = await Create(owner);
        using (var initial = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            initial.StatusCode.Should().Be(HttpStatusCode.OK, await initial.Content.ReadAsStringAsync(testContext.CancellationToken));
            initial.Headers.CacheControl!.NoStore.Should().BeTrue();
            using var json = JsonDocument.Parse(await initial.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(0);
            json.RootElement.GetProperty("advancement").GetProperty("characterLevel").ValueKind.Should().Be(JsonValueKind.Null);
            json.RootElement.GetProperty("numericDecisions").GetArrayLength().Should().Be(0);
            json.RootElement.GetProperty("historicalClassChoices").GetArrayLength().Should().Be(0);
            foreach (var name in new[] { "weaponAttacks", "handIntents", "wieldOffers" })
            {
                json.RootElement.GetProperty("partialResults").TryGetProperty(name, out _).Should().BeFalse();
            }
        }

        using (var historical = await owner.GetAsync($"/api/characters/{oldId}/advancement/build", testContext.CancellationToken))
        {
            historical.StatusCode.Should().Be(HttpStatusCode.OK, await historical.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await historical.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("content").GetProperty("packVersion").GetString().Should().Be("1.0.0");
            json.RootElement.GetProperty("numericDecisions").GetArrayLength().Should().Be(0);
            json.RootElement.GetProperty("historicalClassChoices").GetArrayLength().Should().Be(0);
        }

        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var saved = await ReadStored(id);
        var entry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition(saved.Composition))
            .Advancement!.Entries.Single().EntryId);
        var pin = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default");
        var edit = new FighterAdvancementEditRequest(1, pin, Guid.NewGuid(), entry, 3,
            [new(2, FixedGainMethod.Fixed), new(3, FixedGainMethod.Fixed)]);
        using (var response = await Write(owner, $"/api/characters/{id}/advancement", edit))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(2);
            json.RootElement.GetProperty("build").GetProperty("acceptedRevision").GetInt64().Should().Be(2);
            json.RootElement.GetProperty("advancement").GetProperty("characterLevel").GetInt32().Should().Be(3);
            json.RootElement.GetProperty("advancement").GetProperty("gains").GetArrayLength().Should().Be(3);
            json.RootElement.GetProperty("partialResults").GetProperty("calculationRevision").GetInt64().Should().Be(2);
        }

        var after = await ReadStored(id);
        var stale = edit with { OperationId = Guid.NewGuid() };
        using (var response = await Write(owner, $"/api/characters/{id}/advancement", stale))
        {
            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("code").GetString().Should().Be("character.stale-revision");
        }
        using (var response = await Write(owner, $"/api/characters/{id}/advancement", edit with { TargetClassLevel = 0 }))
        {
            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("code").GetString().Should().Be("character.operation-id-reuse");
        }
        using (var response = await Write(owner, $"/api/characters/{id}/advancement", edit with { ExpectedRevision = -1 }))
        {
            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("code").GetString().Should().Be("character.operation-id-reuse");
        }
        foreach (var (request, status, code) in new[]
        {
            (edit with { ExpectedRevision = 2, OperationId = Guid.NewGuid(), TargetClassLevel = 0 },
                HttpStatusCode.BadRequest, "character.invalid-advancement"),
            (edit with { ExpectedRevision = 2, OperationId = Guid.NewGuid(), EntryId = Guid.NewGuid() },
                HttpStatusCode.Conflict, "character.entry-unavailable"),
            (edit with { ExpectedRevision = 2, OperationId = Guid.NewGuid(),
                    ExpectedContent = new("srd-5.2.1-f05", "1.0.0", "srd521:character:default") },
                HttpStatusCode.Conflict, "character.content-changed"),
            (edit with { ExpectedRevision = 2, OperationId = Guid.Empty },
                HttpStatusCode.BadRequest, "character.invalid-advancement"),
            (edit with { ExpectedRevision = -1, OperationId = Guid.NewGuid() },
                HttpStatusCode.BadRequest, "character.invalid-advancement")
        })
        {
            using var response = await Write(owner, $"/api/characters/{id}/advancement", request);
            response.StatusCode.Should().Be(status, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            problem.RootElement.GetProperty("code").GetString().Should().Be(code);
        }
        using (var malformed = await Write(owner, $"/api/characters/{id}/advancement", new { invalid = true }))
        {
            malformed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using var problem = JsonDocument.Parse(await malformed.Content.ReadAsStringAsync(testContext.CancellationToken));
            problem.RootElement.GetProperty("code").GetString().Should().Be("character.invalid-advancement");
        }
        using (var response = await Write(other, $"/api/characters/{id}/advancement", new { invalid = true }))
        {
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        using (var response = await other.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        using (var anonymous = _host.CreateBrowserClient())
        using (var response = await anonymous.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        (await ReadStored(id)).Should().Be(after);

        var lower = edit with { ExpectedRevision = 2, OperationId = Guid.NewGuid(), TargetClassLevel = 1, NewGains = [] };
        using (var response = await Write(owner, $"/api/characters/{id}/advancement", lower))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        }
        var restore = lower with { ExpectedRevision = 3, OperationId = Guid.NewGuid(), TargetClassLevel = 3 };
        using (var response = await Write(owner, $"/api/characters/{id}/advancement", restore))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        }
        using (var response = await Write(owner, $"/api/characters/{id}/advancement", edit))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("acceptedRevision").GetInt64().Should().Be(2);
            json.RootElement.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(4);
        }
        var restored = await ReadStored(id);
        var savedGains = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(after.Composition)).Advancement!.HitPointGains;
        var restoredGains = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(restored.Composition)).Advancement!.HitPointGains;
        restoredGains.Should().BeEquivalentTo(savedGains);

        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        using var reopenedResponse = await reopened.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        reopenedResponse.StatusCode.Should().Be(HttpStatusCode.OK, await reopenedResponse.Content.ReadAsStringAsync(testContext.CancellationToken));
        using var reopenedJson = JsonDocument.Parse(await reopenedResponse.Content.ReadAsStringAsync(testContext.CancellationToken));
        reopenedJson.RootElement.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(4);
        reopenedJson.RootElement.GetProperty("advancement").GetProperty("characterLevel").GetInt32().Should().Be(3);
        (await ReadStored(id)).Should().Be(restored);
    }

    [TestMethod]
    public async Task ConcurrentIdenticalFixedLevelPostsAcceptOnceAndReplaySameReceipt()
    {
        using (var owner = await SignIn("owner"))
        {
            var id = await CreateSuccessor(owner);
            await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
            var saved = await ReadStored(id);
            var entry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition(saved.Composition))
                .Advancement!.Entries.Single().EntryId);
            await UseGatedStore();
            using var first = await SignIn("owner");
            using var second = await SignIn("owner");
            var request = new FighterAdvancementEditRequest(1,
                new("srd-5.2.1-f05", "1.1.0", "srd521:character:default"),
                Guid.NewGuid(), entry, 2, [new(2, FixedGainMethod.Fixed)]);
            var left = Write(first, $"/api/characters/{id}/advancement", request);
            var right = Write(second, $"/api/characters/{id}/advancement", request);
            await _gate!.BothCandidates.Task.WaitAsync(TimeSpan.FromSeconds(20), testContext.CancellationToken);
            _gate.Release.TrySetResult();
            using var leftResponse = await left;
            using var rightResponse = await right;
            foreach (var response in new[] { leftResponse, rightResponse })
            {
                response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
                json.RootElement.GetProperty("build").GetProperty("acceptedRevision").GetInt64().Should().Be(2);
                json.RootElement.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(2);
            }
            var after = await ReadStored(id);
            after.Revision.Should().Be(2);
            after.ReceiptCount.Should().Be(saved.ReceiptCount + 1);
            BuildRules.Facts(new Ruleset().DeserializePersistedComposition(after.Composition))
                .Advancement!.HitPointGains.Should().HaveCount(2);
        }
    }

    [TestMethod]
    public async Task ConcurrentIdenticalNumericPostsAcceptOneReceiptAndReplay()
    {
        using var owner = await SignIn("owner");
        var id = await CreateSuccessor(owner);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var entry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition))
            .Advancement!.Entries.Single().EntryId);
        var pin = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default");
        using (var response = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(1, pin, Guid.NewGuid(), entry, 4,
                       Enumerable.Range(2, 3).Select(level => new FighterFixedGainRequest(level, FixedGainMethod.Fixed)).ToArray())))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var selection = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:4"], "advancement");
        const string feat = "srd521:general-feat:ability-score-improvement";
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(2, Guid.NewGuid(), selection, [feat]));
        await UseGatedStore();
        using var first = await SignIn("owner");
        using var second = await SignIn("owner");
        var request = new FighterAbilityIncreaseEditRequest(3, pin, Guid.NewGuid(), selection, feat, "ability-increase",
            [new("srd521:ability:constitution", 2)]);
        var left = Write(first, $"/api/characters/{id}/advancement/ability-increases", request);
        var right = Write(second, $"/api/characters/{id}/advancement/ability-increases", request);
        await _gate!.BothCandidates.Task.WaitAsync(TimeSpan.FromSeconds(30), testContext.CancellationToken);
        _gate.Release.TrySetResult();
        using var leftResponse = await left;
        using var rightResponse = await right;
        foreach (var response in new[] { leftResponse, rightResponse })
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("acceptedRevision").GetInt64().Should().Be(4);
            json.RootElement.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(4);
        }
        var stored = await ReadStored(id);
        stored.Revision.Should().Be(4);
        stored.ReceiptCount.Should().Be(4);
    }

    [TestMethod]
    public async Task HistoricalRetainedClassIntentIsReadOnlyAndRevalidatedAtEachLevel()
    {
        using var owner = await SignIn("owner");
        using var other = await SignIn("other");
        var id = await Create(owner);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var stored = await ReadStored(id);
        var oldPin = new CharacterContentBinding("srd-5.2.1-f05", "1.0.0", "srd521:character:default");
        var entry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition(stored.Composition))
            .Advancement!.Entries.Single().EntryId);
        using (var level = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(1, oldPin, Guid.NewGuid(), entry, 4,
                       [new(2, FixedGainMethod.Fixed), new(3, FixedGainMethod.Fixed), new(4, FixedGainMethod.Fixed)])))
        {
            level.StatusCode.Should().Be(HttpStatusCode.OK, await level.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        stored = await ReadStored(id);
        var original = (CharacterComposition)new Ruleset().DeserializePersistedComposition(stored.Composition);
        var facts = BuildRules.Facts(original);
        var old = facts.Advancement!;
        var synthetic = new FighterAdvancementFacts(1, old.Entries,
            [new(entry.ToString("D"), [_fighter, "class-level:3"], "subclass",
                ["srd521:subclass:champion"]),
             new(entry.ToString("D"), [_fighter, "class-level:4"], "advancement",
                ["srd521:origin-feat:alert", "srd521:origin-feat:savage-attacker"]),
             new(entry.ToString("D"), [_fighter, "class-level:6"], "advancement",
                ["srd521:origin-feat:alert"])], old.HitPointGains);
        var composition = new CharacterComposition(original.Build,
            new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, synthetic));
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Composition = JsonSerializer.Serialize(composition, typeof(CharacterComposition));
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        var before = await ReadStored(id);
        using (var response = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK,
                await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            response.Headers.CacheControl!.NoStore.Should().BeTrue();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            var root = json.RootElement;
            root.GetProperty("partialResults").TryGetProperty("featSenses", out _).Should().BeFalse();
            root.GetProperty("numericDecisions").GetArrayLength().Should().Be(0);
            var choices = root.GetProperty("historicalClassChoices");
            choices.GetArrayLength().Should().Be(3);
            choices.EnumerateArray().Select(choice => choice.GetProperty("state").GetString())
                .Should().Equal("unresolved", "invalid", "dormant");
            choices[1].GetProperty("reasons")[0].GetProperty("code").GetString().Should().Be("decision.excess");
            choices[1].GetProperty("answers").EnumerateArray().Select(answer => answer.GetProperty("answerName").GetString())
                .Should().Equal("Alert", "Savage Attacker");
            choices[1].GetProperty("selectionId").GetString().Should().Be(
                FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:4"], "advancement"));
            choices[1].GetProperty("classOrigin").GetProperty("entryId").GetGuid().Should().Be(entry);
            choices[1].GetProperty("classOrigin").GetProperty("grantPath").EnumerateArray()
                .Select(value => value.GetString()).Should().Equal(_fighter, "class-level:4");
            choices[1].GetProperty("classOrigin").GetProperty("decisionId").GetString().Should().Be("advancement");
            choices.EnumerateArray().Should().OnlyContain(choice => choice.GetProperty("reasons").GetArrayLength() > 0);
            root.GetProperty("build").GetProperty("retainedAnswers").EnumerateArray()
                .Should().NotContain(answer => answer.GetProperty("decisionId").GetString()
                    == choices[1].GetProperty("selectionId").GetString());
            choices[1].GetProperty("answers")[0].GetProperty("answerOccurrenceId").GetString().Should().Be(
                FighterChoiceIdentity.Answer(entry, [_fighter, "class-level:4"], "advancement", "srd521:origin-feat:alert"));
            choices[1].GetProperty("answers")[0].GetProperty("answerOccurrenceId").GetString().Should().NotBe(
                choices[2].GetProperty("answers")[0].GetProperty("answerOccurrenceId").GetString());
            root.GetProperty("build").GetProperty("sheet").ValueKind.Should().Be(JsonValueKind.Null);
            var envelope = (await response.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!;
            ValidateEnvelope(envelope, valid: true);
            ValidateEnvelope(envelope with { PartialResults = envelope.PartialResults with { WieldOffers = [] } }, valid: false);
            var historical = envelope.HistoricalClassChoices.ToArray();
            historical[0] = historical[0] with { Reasons = [] };
            ValidateEnvelope(envelope with { HistoricalClassChoices = historical }, valid: false);
            historical = envelope.HistoricalClassChoices.ToArray();
            historical[0] = historical[0] with { Answers = [historical[0].Answers[0] with { AnswerOccurrenceId = "wrong" }] };
            ValidateEnvelope(envelope with { HistoricalClassChoices = historical }, valid: false);
        }
        using (var response = await other.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        using (var response = await Write(owner, $"/api/characters/{id}/advancement/ability-increases",
                   new FighterAbilityIncreaseEditRequest(2, oldPin, Guid.NewGuid(), "selection", "feat", "child",
                       [new("srd521:ability:strength", 2)])))
        {
            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            problem.RootElement.GetProperty("code").GetString().Should().Be("character.decision-unavailable");
        }
        (await ReadStored(id)).Should().Be(before);

        var lowerRequest = new FighterAdvancementEditRequest(2, oldPin, Guid.NewGuid(), entry, 1, []);
        using (var lower = await Write(owner, $"/api/characters/{id}/advancement", lowerRequest))
        {
            lower.StatusCode.Should().Be(HttpStatusCode.OK, await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("historicalClassChoices").EnumerateArray()
                .Select(choice => choice.GetProperty("state").GetString()).Should().Equal("dormant", "dormant", "dormant");
        }
        using (var restore = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(3, oldPin, Guid.NewGuid(), entry, 4, [])))
        {
            restore.StatusCode.Should().Be(HttpStatusCode.OK, await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
            var choices = json.RootElement.GetProperty("historicalClassChoices");
            choices.EnumerateArray().Select(choice => choice.GetProperty("state").GetString())
                .Should().Equal("unresolved", "invalid", "dormant");
            choices[1].GetProperty("selectionId").GetString().Should().Be(
                FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:4"], "advancement"));
        }
        var afterRestore = await ReadStored(id);
        var afterFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(afterRestore.Composition)).Advancement!;
        afterFacts.ClassChoices.Select(choice => choice.Answers.ToArray())
            .Should().BeEquivalentTo(synthetic.ClassChoices.Select(choice => choice.Answers.ToArray()),
                options => options.WithStrictOrdering());
        using (var replay = await Write(owner, $"/api/characters/{id}/advancement", lowerRequest))
        {
            replay.StatusCode.Should().Be(HttpStatusCode.OK, await replay.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await replay.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("acceptedRevision").GetInt64().Should().Be(3);
            json.RootElement.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(4);
            json.RootElement.GetProperty("historicalClassChoices")[1].GetProperty("state").GetString().Should().Be("invalid");
        }
        (await ReadStored(id)).Should().Be(afterRestore);
        foreach (var status in new[] { "pending", "failed", "ready" })
        {
            await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
                .CreateDbContextAsync(testContext.CancellationToken))
            {
                var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                    row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
                record.Status = status;
                record.SheetRevision = 1;
                await context.SaveChangesAsync(testContext.CancellationToken);
            }
            var current = await ReadStored(id);
            using var response = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
            if (status == "ready")
            {
                response.StatusCode.Should().Be(HttpStatusCode.Conflict);
                using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
                problem.RootElement.GetProperty("code").GetString().Should().Be("character.calculation-unavailable");
            }
            else
            {
                response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
                json.RootElement.GetProperty("historicalClassChoices").EnumerateArray()
                    .Select(choice => choice.GetProperty("state").GetString()).Should().Equal("unresolved", "invalid", "dormant");
                json.RootElement.GetProperty("partialResults").GetProperty("statistics").ValueKind.Should().Be(JsonValueKind.Null);
                json.RootElement.GetProperty("build").GetProperty("sheet").ValueKind.Should().Be(JsonValueKind.Null);
            }
            (await ReadStored(id)).Should().Be(current);
        }
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.SheetRevision = 4;
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        var saved = await ReadStored(id);
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        using (var response = await reopened.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("historicalClassChoices")[1].GetProperty("selectionId").GetString()
                .Should().Be(FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:4"], "advancement"));
            json.RootElement.GetProperty("build").GetProperty("content").GetProperty("packVersion").GetString().Should().Be("1.0.0");
        }
        (await ReadStored(id)).Should().Be(saved);
    }

    [TestMethod]
    public async Task AdvancementBuildUsesOneOwnerReadAndPreservesEarlierRevisionDuringRace()
    {
        await _host.DisposeAsync();
        var counter = new ReadCounter();
        var gate = new SnapshotGate();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: services =>
        {
            AddSuccessorFixture(services);
            services.RemoveAll<ICharacterEditStore>();
            services.AddScoped<ICharacterEditStore>(provider => new SnapshotGatedStore(
                new CountingStore(ActivatorUtilities.CreateInstance<CharacterEditStore>(provider), counter), gate));
        }))
            .Build();
        using var owner = await SignIn("owner");
        var id = await CreateSuccessor(owner);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var before = counter.Reads;
        gate.Arm();
        var pending = owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        await gate.Captured.Task.WaitAsync(TimeSpan.FromSeconds(20), testContext.CancellationToken);
        (counter.Reads - before).Should().Be(1);
        await Action(owner, id, "name", new NameCharacterRequest(1, Guid.NewGuid(), "New name"));
        gate.Release.TrySetResult();
        using var response = await pending;
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        var root = json.RootElement;
        root.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(1);
        root.GetProperty("build").GetProperty("name").GetString().Should().Be("Fighter");
        root.GetProperty("partialResults").GetProperty("calculationRevision").GetInt64().Should().Be(1);
        (await ReadStored(id)).Revision.Should().Be(2);
    }

    [TestMethod]
    public async Task HistoricalInvalidReferencesDuplicatesAndGenericIdentityCollisionsFailWithoutMutation()
    {
        using var owner = await SignIn("owner");
        var id = await Create(owner);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var stored = await ReadStored(id);
        var original = (CharacterComposition)new Ruleset().DeserializePersistedComposition(stored.Composition);
        var facts = BuildRules.Facts(original);
        var old = facts.Advancement!;
        var entry = Guid.Parse(old.Entries.Single().EntryId);
        var historical = new FighterAdvancementFacts.ClassChoice(entry.ToString("D"),
            [_fighter, "class-level:3"], "subclass", ["srd521:subclass:champion"]);
        var selectionId = FighterChoiceIdentity.Selection(entry, historical.GrantPath, historical.DecisionId);
        var variants = new[]
        {
            (Choices: facts.Choices, ClassChoices: new[] { historical, historical }),
            (Choices: facts.Choices, ClassChoices: new[] { historical with { Answers = ["srd521:subclass:missing"] } }),
            (Choices: (IReadOnlyDictionary<string, IReadOnlyList<string>>)facts.Choices
                .Concat([new KeyValuePair<string, IReadOnlyList<string>>(selectionId, ["srd521:subclass:champion"])])
                .ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal),
                ClassChoices: new[] { historical })
        };
        foreach (var variant in variants)
        {
            var advancement = new FighterAdvancementFacts(1, old.Entries, variant.ClassChoices, old.HitPointGains);
            var composition = new CharacterComposition(original.Build,
                new BuildFacts(variant.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                    facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, advancement));
            await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
                .CreateDbContextAsync(testContext.CancellationToken))
            {
                var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                    row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
                record.Composition = JsonSerializer.Serialize(composition, typeof(CharacterComposition));
                await context.SaveChangesAsync(testContext.CancellationToken);
            }

            var before = await ReadStored(id);
            using var response = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.Conflict, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            problem.RootElement.GetProperty("code").GetString().Should().Be("character.saved-state-invalid");
            (await ReadStored(id)).Should().Be(before);
        }
    }

    [TestMethod]
    public async Task HistoricalProjectionUsesOneOwnerReadAcrossConcurrentEdit()
    {
        using var owner = await SignIn("owner");
        var id = await Create(owner);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var stored = await ReadStored(id);
        var original = (CharacterComposition)new Ruleset().DeserializePersistedComposition(stored.Composition);
        var facts = BuildRules.Facts(original);
        var old = facts.Advancement!;
        var entry = Guid.Parse(old.Entries.Single().EntryId);
        var historical = new FighterAdvancementFacts(1, old.Entries,
            [new(entry.ToString("D"), [_fighter, "class-level:3"], "subclass",
                ["srd521:subclass:champion"])], old.HitPointGains);
        var composition = new CharacterComposition(original.Build,
            new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, historical));
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Composition = JsonSerializer.Serialize(composition, typeof(CharacterComposition));
            await context.SaveChangesAsync(testContext.CancellationToken);
        }

        await _host.DisposeAsync();
        var counter = new ReadCounter();
        var gate = new SnapshotGate();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: services =>
        {
            services.RemoveAll<ICharacterEditStore>();
            services.AddScoped<ICharacterEditStore>(provider => new SnapshotGatedStore(
                new CountingStore(ActivatorUtilities.CreateInstance<CharacterEditStore>(provider), counter), gate));
        }))
            .Build();
        using var reopened = await SignIn("owner");
        var before = counter.Reads;
        gate.Arm();
        var pending = reopened.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        await gate.Captured.Task.WaitAsync(TimeSpan.FromSeconds(20), testContext.CancellationToken);
        (counter.Reads - before).Should().Be(1);
        await Action(reopened, id, "name", new NameCharacterRequest(1, Guid.NewGuid(), "New name"));
        gate.Release.TrySetResult();
        using var response = await pending;
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        json.RootElement.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(1);
        json.RootElement.GetProperty("partialResults").GetProperty("calculationRevision").GetInt64().Should().Be(1);
        json.RootElement.GetProperty("historicalClassChoices")[0].GetProperty("state").GetString().Should().Be("dormant");
        (await ReadStored(id)).Revision.Should().Be(2);
    }

    [TestMethod]
    public async Task AdvancementBuildRetainsNumericIntentAcrossLowerAndRestore()
    {
        using var owner = await SignIn("owner");
        var id = await CreateSuccessor(owner);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var initial = await ReadStored(id);
        var initialComposition = (CharacterComposition)new Ruleset().DeserializePersistedComposition(initial.Composition);
        var entry = Guid.Parse(BuildRules.Facts(initialComposition).Advancement!.Entries.Single().EntryId);
        var pin = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default");
        var level = new FighterAdvancementEditRequest(1, pin, Guid.NewGuid(), entry, 4,
            Enumerable.Range(2, 3).Select(value => new FighterFixedGainRequest(value, FixedGainMethod.Fixed)).ToArray());
        using (var response = await Write(owner, $"/api/characters/{id}/advancement", level))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        // Seed retained intent to exercise historical and over-capacity state transitions.
        var stored = await ReadStored(id);
        var original = (CharacterComposition)new Ruleset().DeserializePersistedComposition(stored.Composition);
        var facts = BuildRules.Facts(original);
        var advancement = facts.Advancement!;
        string[] path = [_fighter, "class-level:4"];
        const string asi = "srd521:general-feat:ability-score-improvement";
        var synthetic = new FighterAdvancementFacts(2, advancement.Entries,
            [new(entry.ToString("D"), path, "advancement", [asi])], advancement.HitPointGains,
            [new(entry.ToString("D"), path, "advancement", asi, "ability-increase",
                [new("srd521:ability:constitution", 2)])]);
        var composition = new CharacterComposition(original.Build,
            new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, synthetic));
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Composition = JsonSerializer.Serialize(composition, typeof(CharacterComposition));
            await context.SaveChangesAsync(testContext.CancellationToken);
        }

        async Task AssertItem(string state, string availability)
        {
            using var response = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("partialResults").TryGetProperty("wieldOffers", out _).Should().BeFalse();
            json.RootElement.GetProperty("partialResults").TryGetProperty("featSenses", out _).Should().BeFalse();
            var oldEnvelope = (await response.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!;
            ValidateEnvelope(oldEnvelope, valid: true);
            ValidateEnvelope(oldEnvelope with { PartialResults = oldEnvelope.PartialResults with { WieldOffers = [] } }, valid: false);
            var currentComposition = new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition);
            var currentRules = (BuildRules)_host.Services.GetRequiredService<ICharacterBuildPolicyResolver>()
                .Required("DND5E5", pin);
            ValidateEnvelopeSources(oldEnvelope, currentRules, currentComposition, valid: true);
            if (state == "inactive")
            {
                var dormant = oldEnvelope.NumericDecisions.Single();
                var savedIncrease = dormant.Intent!.Increases.Single();
                var forged = dormant with
                {
                    ParentEligibility = new(DndNumericDecisionResponse.QualificationState.Eligible, []),
                    Availability = new(DndNumericDecisionResponse.AvailabilityState.Available, []),
                    State = DndNumericDecisionResponse.DecisionState.Valid,
                    Reasons = [],
                    Intent = new([savedIncrease with { Applied = 2, Suppressed = 0 }])
                };
                ValidateEnvelope(oldEnvelope with { NumericDecisions = [forged] }, valid: false);
                ValidateEnvelopeSources(oldEnvelope with { NumericDecisions = [forged] },
                    currentRules, currentComposition, valid: false);
            }
            var item = json.RootElement.GetProperty("numericDecisions").EnumerateArray().Should().ContainSingle().Subject;
            item.GetProperty("state").GetString().Should().Be(state);
            item.GetProperty("availability").GetProperty("state").GetString().Should().Be(availability);
            item.GetProperty("featId").GetString().Should().Be(asi);
            var increase = item.GetProperty("intent").GetProperty("increases").EnumerateArray().Should().ContainSingle().Subject;
            increase.GetProperty("amount").GetInt32().Should().Be(2);
            if (state == "valid")
            {
                increase.GetProperty("applied").GetInt32().Should().Be(2);
                increase.GetProperty("suppressed").GetInt32().Should().Be(0);
            }
            else
            {
                increase.GetProperty("applied").ValueKind.Should().Be(JsonValueKind.Null);
                increase.GetProperty("suppressed").ValueKind.Should().Be(JsonValueKind.Null);
            }
            increase.GetProperty("source").GetString().Should().Be(item.GetProperty("answerOccurrenceId").GetString());
        }
        await AssertItem("valid", "available");

        var overCapacity = new FighterAdvancementFacts(2, advancement.Entries,
            [new(entry.ToString("D"), path, "advancement", [asi, "srd521:general-feat:grappler"])],
            advancement.HitPointGains, synthetic.AbilityIncreases);
        var overCapacityComposition = new CharacterComposition(original.Build,
            new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, overCapacity));
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Composition = JsonSerializer.Serialize(overCapacityComposition, typeof(CharacterComposition));
            record.Status = "pending";
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        using (var response = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            var item = json.RootElement.GetProperty("numericDecisions").EnumerateArray()
                .Single(value => value.GetProperty("featId").GetString() == asi);
            item.GetProperty("state").GetString().Should().Be("invalid");
            item.GetProperty("availability").GetProperty("state").GetString().Should().Be("unavailable");
            item.GetProperty("parentEligibility").ValueKind.Should().Be(JsonValueKind.Null);
            item.GetProperty("intent").GetProperty("increases")[0].GetProperty("applied").ValueKind.Should().Be(JsonValueKind.Null);
        }
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Composition = JsonSerializer.Serialize(composition, typeof(CharacterComposition));
            record.Status = "ready";
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        await AssertItem("valid", "available");
        var lower = level with { ExpectedRevision = 2, OperationId = Guid.NewGuid(), TargetClassLevel = 3, NewGains = [] };
        using (var response = await Write(owner, $"/api/characters/{id}/advancement", lower))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        await AssertItem("inactive", "unavailable");
        using (var response = await Write(owner, $"/api/characters/{id}/advancement",
                   lower with { ExpectedRevision = 3, OperationId = Guid.NewGuid(), TargetClassLevel = 4 }))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        await AssertItem("valid", "available");
    }

    [TestMethod]
    public async Task AdvancementLevelFiveProjectsResolvedFixedHitPointsAndUnsupportedClassChoices()
    {
        using var owner = await SignIn("owner");
        var id = await CreateSuccessor(owner);
        await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(0, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        await Action(owner, id, "ability-scores", new AssignCharacterAbilitiesRequest(1, Guid.NewGuid(),
            new Dictionary<string, int> { ["constitution"] = 14 }));
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(2, Guid.NewGuid(), _selection, [_fighter]));
        var before = await ReadStored(id);
        var entry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition(before.Composition))
            .Advancement!.Entries.Single().EntryId);
        var edit = new FighterAdvancementEditRequest(3,
            new("srd-5.2.1-f05", "1.1.0", "srd521:character:default"), Guid.NewGuid(), entry, 5,
            Enumerable.Range(2, 4).Select(level => new FighterFixedGainRequest(level, FixedGainMethod.Fixed)).ToArray());
        using var response = await Write(owner, $"/api/characters/{id}/advancement", edit);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        var root = json.RootElement;
        var partial = root.GetProperty("partialResults").GetProperty("statistics").EnumerateArray().ToArray();
        partial.Single(item => item.GetProperty("semanticRole").GetString() == "character-level")
            .GetProperty("value").GetInt32().Should().Be(5);
        partial.Single(item => item.GetProperty("semanticRole").GetString() == "maximum-hit-points")
            .GetProperty("value").GetInt32().Should().Be(44);
        var selectionId = FighterChoiceIdentity.Selection(entry,
            ["srd521:class:fighter", "class-level:4"], "advancement");
        var selection = root.GetProperty("build").GetProperty("selections").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == selectionId);
        selection.GetProperty("options").EnumerateArray()
            .Should().Contain(item => item.GetProperty("id").GetString() == "srd521:general-feat:ability-score-improvement");
        var annotation = root.GetProperty("choiceAnnotations").GetProperty("selections").EnumerateArray()
            .Single(item => item.GetProperty("selectionId").GetString() == selectionId);
        annotation.GetProperty("originKind").GetString().Should().Be("class");
        annotation.GetProperty("optionSupports").EnumerateArray()
            .Single(item => item.GetProperty("optionId").GetString() == "srd521:general-feat:ability-score-improvement")
            .GetProperty("implementationSupport").GetProperty("state").GetString().Should().Be("supported");
    }

    [TestMethod]
    public async Task NumericAsiHttpJourneySavesCalculatesReplaysAndRestoresIntent()
    {
        using var owner = await SignIn("owner");
        using var other = await SignIn("other");
        var id = await CreateSuccessor(owner);
        var historicalId = await Create(owner);
        var historicalPin = new CharacterContentBinding("srd-5.2.1-f05", "1.0.0", "srd521:character:default");
        var oldEdit = new FighterAbilityIncreaseEditRequest(0, historicalPin, Guid.NewGuid(), "forged",
            "srd521:general-feat:ability-score-improvement", "ability-increase",
            [new("srd521:ability:constitution", 2)]);
        var oldBefore = await ReadStored(historicalId);
        using (var response = await Write(owner, $"/api/characters/{historicalId}/advancement/ability-increases", oldEdit))
        {
            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("code").GetString().Should().Be("character.decision-unavailable");
        }
        (await ReadStored(historicalId)).Should().Be(oldBefore);
        await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(0, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        await Action(owner, id, "ability-scores", new AssignCharacterAbilitiesRequest(1, Guid.NewGuid(),
            new Dictionary<string, int> { ["constitution"] = 14 }));
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(2, Guid.NewGuid(), _selection, [_fighter]));
        var entry = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition))
            .Advancement!.Entries.Single().EntryId);
        var pin = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default");
        var level = new FighterAdvancementEditRequest(3, pin, Guid.NewGuid(), entry, 4,
            Enumerable.Range(2, 3).Select(value => new FighterFixedGainRequest(value, FixedGainMethod.Fixed)).ToArray());
        using (var response = await Write(owner, $"/api/characters/{id}/advancement", level))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var selection = FighterChoiceIdentity.Selection(entry, [_fighter, "class-level:4"], "advancement");
        const string feat = "srd521:general-feat:ability-score-improvement";
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(4, Guid.NewGuid(), selection, [feat]));
        using (var response = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            var item = json.RootElement.GetProperty("numericDecisions")[0];
            item.GetProperty("state").GetString().Should().Be("missing");
            item.GetProperty("availability").GetProperty("state").GetString().Should().Be("available");
        }
        var edit = new FighterAbilityIncreaseEditRequest(5, pin, Guid.NewGuid(), selection, feat, "ability-increase",
            [new("srd521:ability:constitution", 2)]);
        using (var response = await Write(owner, $"/api/characters/{id}/advancement/ability-increases", edit))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            var root = json.RootElement;
            root.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(6);
            root.GetProperty("build").GetProperty("acceptedRevision").GetInt64().Should().Be(6);
            var item = root.GetProperty("numericDecisions")[0];
            item.GetProperty("state").GetString().Should().Be("valid");
            var increase = item.GetProperty("intent").GetProperty("increases")[0];
            increase.GetProperty("applied").GetInt32().Should().Be(2);
            increase.GetProperty("suppressed").GetInt32().Should().Be(0);
            root.GetProperty("partialResults").GetProperty("statistics").EnumerateArray()
                .Single(item => item.GetProperty("semanticRole").GetString() == "maximum-hit-points")
                .GetProperty("value").GetInt32().Should().Be(40);
        }
        var saved = await ReadStored(id);
        foreach (var request in new[] { edit with { OperationId = Guid.NewGuid() }, edit with { ExpectedRevision = -1 } })
        {
            using var response = await Write(owner, $"/api/characters/{id}/advancement/ability-increases", request);
            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("code").GetString().Should().Be(request.OperationId == edit.OperationId
                ? "character.operation-id-reuse" : "character.stale-revision");
        }
        using (var response = await Write(other, $"/api/characters/{id}/advancement/ability-increases", edit))
        {
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        using (var response = await Write(owner, $"/api/characters/{id}/advancement/ability-increases", edit))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("acceptedRevision").GetInt64().Should().Be(6);
        }
        (await ReadStored(id)).Should().Be(saved);
        foreach (var status in new[] { "pending", "failed" })
        {
            await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
                .CreateDbContextAsync(testContext.CancellationToken))
            {
                var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                    row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
                record.Status = status;
                await context.SaveChangesAsync(testContext.CancellationToken);
            }
            using var response = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            var item = json.RootElement.GetProperty("numericDecisions")[0];
            item.GetProperty("state").GetString().Should().Be("unresolved");
            item.GetProperty("availability").GetProperty("state").GetString().Should().Be("unresolved");
            item.GetProperty("intent").GetProperty("increases")[0].GetProperty("applied").ValueKind.Should().Be(JsonValueKind.Null);
        }
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Status = "ready";
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        using (var response = await Write(owner, $"/api/characters/{id}/advancement/ability-increases",
                   edit with { ExpectedRevision = 6, OperationId = Guid.NewGuid(), SelectionId = "forged" }))
        {
            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("code").GetString().Should().Be("character.decision-unavailable");
        }
        (await ReadStored(id)).Should().Be(saved);
        var lower = level with { ExpectedRevision = 6, OperationId = Guid.NewGuid(), TargetClassLevel = 3, NewGains = [] };
        using (var response = await Write(owner, $"/api/characters/{id}/advancement", lower))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        using (var response = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            var item = json.RootElement.GetProperty("numericDecisions")[0];
            item.GetProperty("state").GetString().Should().Be("inactive");
            item.GetProperty("intent").GetProperty("increases")[0].GetProperty("applied").ValueKind.Should().Be(JsonValueKind.Null);
        }
        using (var response = await Write(owner, $"/api/characters/{id}/advancement/ability-increases",
                   edit with { ExpectedRevision = 7, OperationId = Guid.NewGuid() }))
        {
            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        using (var response = await Write(owner, $"/api/characters/{id}/advancement",
                   lower with { ExpectedRevision = 7, OperationId = Guid.NewGuid(), TargetClassLevel = 4 }))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        using (var response = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("numericDecisions")[0].GetProperty("state").GetString().Should().Be("valid");
        }
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        using var reopenedResponse = await reopened.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        reopenedResponse.StatusCode.Should().Be(HttpStatusCode.OK, await reopenedResponse.Content.ReadAsStringAsync(testContext.CancellationToken));
        using var reopenedJson = JsonDocument.Parse(await reopenedResponse.Content.ReadAsStringAsync(testContext.CancellationToken));
        reopenedJson.RootElement.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(8);
        reopenedJson.RootElement.GetProperty("numericDecisions")[0].GetProperty("state").GetString().Should().Be("valid");
    }

    [TestMethod]
    public async Task AdvancementBuildDoesNotExposeCalculatedValuesForPendingFailedOrMismatchedMarker()
    {
        using var owner = await SignIn("owner");
        var id = await CreateSuccessor(owner);
        using (var initial = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            initial.StatusCode.Should().Be(HttpStatusCode.OK, await initial.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await initial.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(0);
            json.RootElement.GetProperty("partialResults").GetProperty("calculationRevision").GetInt64().Should().Be(0);
            json.RootElement.GetProperty("partialResults").GetProperty("calculationStatus").GetString().Should().Be("ready");
        }
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        foreach (var status in new[] { "pending", "failed", "ready" })
        {
            await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
                .CreateDbContextAsync(testContext.CancellationToken))
            {
                var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                    row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
                record.Status = status;
                record.SheetRevision = 0; // deliberately stale completion evidence
                await context.SaveChangesAsync(testContext.CancellationToken);
            }

            var before = await ReadStored(id);
            using var response = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
            if (status == "ready")
            {
                response.StatusCode.Should().Be(HttpStatusCode.Conflict);
                response.Headers.CacheControl!.NoStore.Should().BeTrue();
                using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
                problem.RootElement.GetProperty("code").GetString().Should().Be("character.calculation-unavailable");
            }
            else
            {
                response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
                var partial = json.RootElement.GetProperty("partialResults");
                partial.GetProperty("calculationStatus").GetString().Should().Be(status);
                partial.GetProperty("statistics").ValueKind.Should().Be(JsonValueKind.Null);
                partial.GetProperty("entries").ValueKind.Should().Be(JsonValueKind.Null);
                json.RootElement.GetProperty("build").GetProperty("sheet").ValueKind.Should().Be(JsonValueKind.Null);
                var envelope = (await response.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!;
                ValidateEnvelope(envelope, valid: true);
                ValidateEnvelope(envelope with
                {
                    PartialResults = envelope.PartialResults with { Statistics = [] }
                }, valid: false);
                foreach (var gain in json.RootElement.GetProperty("advancement").GetProperty("gains").EnumerateArray())
                {
                    gain.GetProperty("currentConstitutionModifier").ValueKind.Should().Be(JsonValueKind.Null);
                    gain.GetProperty("currentContribution").ValueKind.Should().Be(JsonValueKind.Null);
                }
            }
            (await ReadStored(id)).Should().Be(before);
        }
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(
                row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
            record.Status = "ready";
            record.SheetRevision = null;
            await context.SaveChangesAsync(testContext.CancellationToken);
        }
        var noMarker = await ReadStored(id);
        using var missing = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        missing.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var missingProblem = JsonDocument.Parse(await missing.Content.ReadAsStringAsync(testContext.CancellationToken));
        missingProblem.RootElement.GetProperty("code").GetString().Should().Be("character.calculation-unavailable");
        (await ReadStored(id)).Should().Be(noMarker);
    }

    [TestMethod]
    public async Task OneReadEnvelopeDoesNotPublishLateCompletionOverNewerRevision()
    {
        await _host.DisposeAsync();
        var calculation = new DelayedFirstCalculation();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: services => services.AddSingleton<ICharacterSheetCalculation>(calculation)))
            .Build();
        using var owner = await SignIn("owner");
        using var second = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = "1.3.0",
            CharacterElementId = "srd521:character:default", Name = "Initial"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        var firstRequest = new NameCharacterRequest(0, Guid.NewGuid(), "Earlier");
        var first = Write(owner, $"/api/characters/{id}/name", firstRequest);
        try
        {
            await calculation.Started.Task.WaitAsync(TimeSpan.FromSeconds(30), testContext.CancellationToken);
            using (var pending = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
            {
                pending.StatusCode.Should().Be(HttpStatusCode.OK, await pending.Content.ReadAsStringAsync(testContext.CancellationToken));
                using var json = JsonDocument.Parse(await pending.Content.ReadAsStringAsync(testContext.CancellationToken));
                json.RootElement.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(1);
                json.RootElement.GetProperty("partialResults").GetProperty("calculationStatus").GetString().Should().Be("pending");
                json.RootElement.GetProperty("partialResults").GetProperty("statistics").ValueKind.Should().Be(JsonValueKind.Null);
            }
            var later = await Action(second, id, "name", new NameCharacterRequest(1, Guid.NewGuid(), "Later"));
            later.Revision.Should().Be(2);
            later.Status.Should().Be("ready");
            calculation.Release.TrySetResult();
            using var earlier = await first;
            earlier.StatusCode.Should().Be(HttpStatusCode.OK, await earlier.Content.ReadAsStringAsync(testContext.CancellationToken));
            var response = (await earlier.Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken))!;
            response.AcceptedRevision.Should().Be(1);
            response.Revision.Should().Be(2);
            var saved = await ReadStored(id);
            using var current = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
            current.StatusCode.Should().Be(HttpStatusCode.OK, await current.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var envelope = JsonDocument.Parse(await current.Content.ReadAsStringAsync(testContext.CancellationToken));
            envelope.RootElement.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(2);
            envelope.RootElement.GetProperty("build").GetProperty("name").GetString().Should().Be("Later");
            envelope.RootElement.GetProperty("partialResults").GetProperty("calculationRevision").GetInt64().Should().Be(2);
            envelope.RootElement.GetProperty("partialResults").GetProperty("calculationStatus").GetString().Should().Be("ready");
            (await ReadStored(id)).Should().Be(saved);
        }
        finally
        {
            calculation.Release.TrySetResult();
        }
    }

    private sealed class DelayedFirstCalculation : ICharacterSheetCalculation
    {
        private int _calls;
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<CharacterSheetResponse?> CalculateAsync(ICharacterBuildRules rules, ICharacterComposition composition)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                Started.TrySetResult();
                await Release.Task;
            }
            return await new DndCharacterSheetCalculation().CalculateAsync(rules, composition);
        }
    }

    [TestMethod]
    public async Task AdvancementBuildOpenApiKeepsGenericSchemasAndRequiresDndEnvelope()
    {
        using var client = _host.CreateBrowserClient();
        using var json = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json", testContext.CancellationToken));
        var paths = json.RootElement.GetProperty("paths");
        foreach (var (path, method) in new[]
        {
            ("/api/characters/{characterId}/advancement/build", "get"),
            ("/api/characters/{characterId}/advancement", "post"),
            ("/api/characters/{characterId}/advancement/ability-increases", "post"),
            ("/api/characters/{characterId}/advancement/wield", "post"),
            ("/api/characters/{characterId}/advancement/wield/clear-intent", "post")
        })
        {
            var responses = paths.GetProperty(path).GetProperty(method).GetProperty("responses");
            foreach (var status in new[] { "200", "401", "404", "409" })
            {
                responses.TryGetProperty(status, out _).Should().BeTrue(status);
            }

            responses.GetProperty("200").GetProperty("content").GetProperty("application/json")
                .GetProperty("schema").GetProperty("$ref").GetString()
                .Should().Be("#/components/schemas/DndF05BuildResponse");
        }
        var schemas = json.RootElement.GetProperty("components").GetProperty("schemas");
        AssertRequired(schemas.GetProperty("FighterWieldEditRequest"), "expectedRevision", "expectedContent",
            "operationId", "weaponOwnedItemId", "handIds");
        AssertRequired(schemas.GetProperty("FighterClearWieldEditRequest"), "expectedRevision", "expectedContent",
            "operationId", "ownedItemId");
        AssertRequired(schemas.GetProperty("DndWieldOffer"), "ownedItemId", "elementId", "state",
            "reasons", "choices", "automaticHandIds");
        var partialProperties = schemas.GetProperty("DndPartialResults").GetProperty("properties");
        foreach (var name in new[] { "weaponAttacks", "handIntents", "wieldOffers" })
        {
            partialProperties.GetProperty(name).GetRawText().Should().Contain("\"null\"");
        }

        AssertRequired(schemas.GetProperty("FighterAbilityIncreaseEditRequest"), "expectedRevision",
            "expectedContent", "operationId", "selectionId", "featId", "childDecisionId", "increases");
        AssertRequired(schemas.GetProperty("DndF05BuildResponse"),
            "build", "advancement", "partialResults", "choiceAnnotations", "numericDecisions", "historicalClassChoices");
        AssertRequired(schemas.GetProperty("DndHistoricalClassChoice"), "selectionId", "classOrigin", "state", "reasons", "answers");
        schemas.GetProperty("ChoiceState").GetProperty("enum").EnumerateArray().Select(value => value.GetString())
            .Should().Equal("dormant", "invalid", "unresolved");
        AssertRequired(schemas.GetProperty("DndNumericDecisionResponse"), "selectionId", "classOrigin",
            "featId", "answerOccurrenceId", "childDecisionId", "parentRelationship", "parentEligibility",
            "implementationSupport", "availability", "allowedAbilities", "options", "maximum", "state", "reasons", "intent");
        schemas.GetProperty("DecisionState").GetProperty("enum").EnumerateArray().Select(value => value.GetString())
            .Should().Equal("missing", "valid", "invalid", "unresolved", "inactive");
        schemas.GetProperty("AvailabilityState").GetProperty("enum").EnumerateArray().Select(value => value.GetString())
            .Should().Equal("available", "unavailable", "unresolved");
        var numericProperties = schemas.GetProperty("DndNumericDecisionResponse").GetProperty("properties");
        numericProperties.GetProperty("parentEligibility").GetRawText().Should().Contain("\"null\"");
        numericProperties.GetProperty("intent").GetRawText().Should().Contain("\"null\"");
        var generic = schemas.GetProperty("CharacterBuildResponse").GetProperty("properties");
        generic.TryGetProperty("numericDecisions", out _).Should().BeFalse();
        generic.TryGetProperty("choiceAnnotations", out _).Should().BeFalse();
        schemas.GetProperty("DndAdvancementResponse").GetProperty("properties").GetProperty("entries")
            .GetProperty("items").GetProperty("$ref").GetString().Should().Be("#/components/schemas/DndAdvancementEntry");
        schemas.GetProperty("DndPartialResults").GetProperty("properties").GetProperty("entries")
            .GetProperty("items").GetProperty("$ref").GetString().Should().Be("#/components/schemas/DndReminderEntry");
        AssertRequired(schemas.GetProperty("DndAdvancementEntry"),
            "entryId", "classElementId", "label", "order", "classLevel", "active", "isPrimary");
        AssertRequired(schemas.GetProperty("DndReminderEntry"),
            "id", "name", "state", "description", "usage", "sources", "issues");
        var role = schemas.GetProperty("SemanticRole").GetProperty("enum").EnumerateArray().ToArray();
        role.Should().OnlyContain(value => value.ValueKind == JsonValueKind.String);
        role.Select(value => value.GetString()).Should().Equal("character-level", "maximum-hit-points");
        var roleProperty = schemas.GetProperty("Statistic").GetProperty("properties").GetProperty("semanticRole");
        roleProperty.GetProperty("oneOf").EnumerateArray()
            .Count(value => value.TryGetProperty("type", out var kind) && kind.GetString() == "null").Should().Be(1);
        schemas.GetProperty("DndWeaponMasteryKind").GetProperty("enum").EnumerateArray()
            .Should().OnlyContain(value => value.ValueKind == JsonValueKind.String);
        var masteryEffect = schemas.GetProperty("DndWeaponMasteryResult").GetProperty("properties").GetProperty("effect");
        masteryEffect.GetProperty("oneOf").EnumerateArray()
            .Count(value => value.TryGetProperty("type", out var kind) && kind.GetString() == "null").Should().Be(1);
        foreach (var (name, property) in new[]
        {
            ("FighterAdvancementEditRequest", "expectedRevision"),
            ("FighterAdvancementEditRequest", "targetClassLevel"),
            ("FighterAbilityIncreaseRequest", "amount"),
            ("DndNumericDecisionResponse", "maximum"),
            ("DndPartialResults", "calculationRevision")
        })
        {
            var value = schemas.GetProperty(name).GetProperty("properties").GetProperty(property);
            value.GetRawText().Should().Contain("\"integer\"").And.NotContain("\"string\"");
        }
        schemas.GetProperty("AdvancementOptionsResponse").GetProperty("properties").GetProperty("restoredClassLevels")
            .GetProperty("items").GetRawText().Should().Contain("\"integer\"").And.NotContain("\"string\"");
        schemas.GetProperty("FighterFixedGainRequest").GetProperty("properties").GetProperty("classLevel")
            .GetProperty("maximum").GetInt64().Should().Be(int.MaxValue);
        foreach (var name in new[] { "FighterAdvancementEditRequest", "FighterAbilityIncreaseEditRequest",
            "FighterWieldEditRequest", "FighterClearWieldEditRequest", "FighterFixedGainRequest",
            "FighterAbilityIncreaseRequest" })
        {
            schemas.GetProperty(name).GetProperty("additionalProperties").GetBoolean().Should().BeFalse(name);
        }
        foreach (var name in new[] { "FighterAdvancementEditRequest", "FighterAbilityIncreaseEditRequest",
            "FighterWieldEditRequest", "FighterClearWieldEditRequest" })
        {
            var binding = schemas.GetProperty(name).GetProperty("properties").GetProperty("expectedContent");
            binding.GetProperty("additionalProperties").GetBoolean().Should().BeFalse(name);
            AssertRequired(binding, "packId", "packVersion", "characterElementId");
        }
    }

    [TestMethod]
    public async Task DndOpenApiStrictWireAndNullableRolesMatchRuntime()
    {
        using var owner = await SignIn("owner");
        var id = await CreateSuccessor(owner);
        using var openApi = JsonDocument.Parse(await owner.GetStringAsync("/openapi/v1.json", testContext.CancellationToken));
        var schemas = openApi.RootElement.GetProperty("components").GetProperty("schemas");
        var roleSchema = schemas.GetProperty("SemanticRole").GetProperty("enum").EnumerateArray().ToArray();
        var branches = schemas.GetProperty("Statistic").GetProperty("properties").GetProperty("semanticRole")
            .GetProperty("oneOf").EnumerateArray().ToArray();
        using var read = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        using var response = JsonDocument.Parse(await read.Content.ReadAsStringAsync(testContext.CancellationToken));
        response.RootElement.GetProperty("partialResults").GetProperty("calculationRevision").ValueKind
            .Should().Be(JsonValueKind.Number);
        var roles = response.RootElement.GetProperty("partialResults").GetProperty("statistics").EnumerateArray()
            .Select(statistic => statistic.GetProperty("semanticRole")).ToArray();
        roles.Should().Contain(role => role.ValueKind == JsonValueKind.Null);
        foreach (var role in roles)
        {
            var matches = branches.Count(branch =>
                branch.TryGetProperty("type", out var type) && type.GetString() == "null" && role.ValueKind == JsonValueKind.Null
                || branch.TryGetProperty("$ref", out var reference)
                    && reference.GetString() == "#/components/schemas/SemanticRole"
                    && roleSchema.Any(value => value.ValueKind == role.ValueKind
                        && value.ValueKind == JsonValueKind.String && value.GetString() == role.GetString()));
            matches.Should().Be(1);
        }

        var levelSchema = schemas.GetProperty("FighterAdvancementEditRequest");
        levelSchema.GetProperty("properties").GetProperty("expectedRevision").GetRawText()
            .Should().Contain("\"integer\"").And.NotContain("\"string\"");
        levelSchema.GetProperty("additionalProperties").GetBoolean().Should().BeFalse();
        levelSchema.GetProperty("properties").GetProperty("expectedContent").GetProperty("additionalProperties")
            .GetBoolean().Should().BeFalse();
        var pin = new { packId = "srd-5.2.1-f05", packVersion = "1.1.0", characterElementId = "srd521:character:default" };
        var operation = Guid.NewGuid();
        var entry = Guid.NewGuid();
        var endpoint = $"/api/characters/{id}/advancement";
        using var valid = await Write(owner, endpoint, new
        {
            expectedRevision = 0, expectedContent = pin, operationId = operation, entryId = entry,
            targetClassLevel = 2, newGains = Array.Empty<object>()
        });
        valid.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var validProblem = JsonDocument.Parse(await valid.Content.ReadAsStringAsync(testContext.CancellationToken));
        validProblem.RootElement.GetProperty("code").GetString().Should().Be("character.entry-unavailable");
        using var quoted = await Write(owner, endpoint, new
        {
            expectedRevision = "0", expectedContent = pin, operationId = operation, entryId = entry,
            targetClassLevel = 2, newGains = Array.Empty<object>()
        });
        quoted.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var extra = await Write(owner, endpoint, new
        {
            expectedRevision = 0, expectedContent = pin, operationId = operation, entryId = entry,
            targetClassLevel = 2, newGains = Array.Empty<object>(), unexpected = 1
        });
        extra.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var nestedExtra = await Write(owner, endpoint, new
        {
            expectedRevision = 0, expectedContent = new { pin.packId, pin.packVersion, pin.characterElementId, unexpected = 1 },
            operationId = operation, entryId = entry, targetClassLevel = 2, newGains = Array.Empty<object>()
        });
        nestedExtra.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var overflow = await Write(owner, endpoint, new
        {
            expectedRevision = 0, expectedContent = pin, operationId = operation, entryId = entry,
            targetClassLevel = (long)int.MaxValue + 1, newGains = Array.Empty<object>()
        });
        overflow.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var numericQuoted = await Write(owner, $"/api/characters/{id}/advancement/ability-increases", new
        {
            expectedRevision = 0, expectedContent = pin, operationId = operation, selectionId = "not-a-selection",
            featId = "not-a-feat", childDecisionId = "ability-increase",
            increases = new[] { new { abilityId = "srd521:ability:strength", amount = "1" } }
        });
        numericQuoted.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var wieldExtra = await Write(owner, $"/api/characters/{id}/advancement/wield", new
        {
            expectedRevision = 0, expectedContent = pin, operationId = operation,
            weaponOwnedItemId = (string?)null, handIds = (string[]?)null, unexpected = 1
        });
        wieldExtra.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadStored(id)).Revision.Should().Be(0);
    }

    [TestMethod]
    public async Task SuccessorCreationAndHistoricalPinReopenStayExact()
    {
        using var owner = await SignIn("owner");
        var oldId = await Create(owner);
        var id = await CreateSuccessor(owner);
        var initial = await ReadStored(id);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(initial.Composition));
        facts.Advancement!.Version.Should().Be(4);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var successor = await ReadStored(id);
        BuildRules.Facts(new Ruleset().DeserializePersistedComposition(successor.Composition))
            .Advancement!.Version.Should().Be(4);
        var oldBefore = await ReadStored(oldId);

        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        using var oldResponse = await reopened.GetAsync($"/api/characters/{oldId}/build", testContext.CancellationToken);
        using var newResponse = await reopened.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        oldResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        newResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        (await oldResponse.Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken))!
            .Content.PackVersion.Should().Be("1.0.0");
        (await newResponse.Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken))!
            .Content.PackVersion.Should().Be("1.1.0");
        (await ReadStored(oldId)).Should().Be(oldBefore);
        (await ReadStored(id)).Should().Be(successor);
    }

    [TestMethod]
    public async Task SuccessorMagicInitiateIsVisibleButRejectedWithoutMutation()
    {
        using var owner = await SignIn("owner");
        var id = await CreateSuccessor(owner);
        var species = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            0, Guid.NewGuid(), "srd521:character:default/species", ["srd521:species:human"]));
        var selection = species.Selections.Single(item =>
            item.Id == "srd521:character:default/species/srd521:species:human/versatile");
        selection.Options.Should().Contain(option => option.Id == "srd521:origin-feat:magic-initiate");
        var before = await ReadStored(id);
        using var result = await Write(owner, $"/api/characters/{id}/choices", new RecordCharacterChoiceRequest(
            1, Guid.NewGuid(), selection.Id, ["srd521:origin-feat:magic-initiate"]));
        result.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var problem = JsonDocument.Parse(await result.Content.ReadAsStringAsync(testContext.CancellationToken));
        problem.RootElement.GetProperty("code").GetString().Should().Be("character.dependency-unavailable");
        (await ReadStored(id)).Should().Be(before);
    }

    [TestMethod]
    public async Task SuccessorCoordinatorPersistsAndRestoresFixedGainsWithoutPresentingBaselineAsCurrent()
    {
        using var owner = await SignIn("owner");
        var id = await CreateSuccessor(owner);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var initial = await ReadStored(id);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(initial.Composition));
        var entryId = Guid.Parse(facts.Advancement!.Entries.Single().EntryId);
        using (var response = await owner.GetAsync(
            OptionsPath(id, entryId.ToString("D"), 3, 1).Replace("expectedPackVersion=1.0.0", "expectedPackVersion=1.1.0"),
            testContext.CancellationToken))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var options = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            options.RootElement.GetProperty("sourceContent").GetProperty("packVersion").GetString().Should().Be("1.1.0");
            options.RootElement.GetProperty("requiredNewGains").GetArrayLength().Should().Be(2);
        }
        Guid ownerId;
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            ownerId = (await context.Set<Character>().SingleAsync(
                character => character.Id == new CharacterId(id), testContext.CancellationToken)).OwnerId;
        }
        using var scope = _host.Services.CreateScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var previous = accessor.HttpContext;
        accessor.HttpContext = OwnedContext(ownerId);
        try
        {
            var coordinator = scope.ServiceProvider.GetRequiredService<ICharacterCapabilityEditCoordinator>();
            var content = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default");
            var request = new SyntheticLevelRequest(1, Guid.NewGuid(), content, entryId, 3,
                [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed),
                 new(3, FighterAdvancementFacts.HitPointGainMethod.Fixed)]);
            (await coordinator.EditAsync(id, request, request.Command, testContext.CancellationToken))!
                .AcceptedRevision.Should().Be(2);
            var saved = await ReadStored(id);
            var savedFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(saved.Composition)).Advancement!;
            savedFacts.Version.Should().Be(4);
            savedFacts.Entries.Single().ClassLevel.Should().Be(3);
            savedFacts.HitPointGains.Should().HaveCount(3);
            if (saved.Sheet is not null)
            {
                using var sheet = JsonDocument.Parse(saved.Sheet);
                sheet.RootElement.GetProperty("Statistics").EnumerateArray()
                    .Single(item => item.GetProperty("Id").GetString() == "hit-points")
                    .GetProperty("Value").GetInt32().Should().Be(25);
            }
            var lower = request with { ExpectedRevision = 2, OperationId = Guid.NewGuid(), TargetClassLevel = 1, NewGains = [] };
            (await coordinator.EditAsync(id, lower, lower.Command, testContext.CancellationToken))!
                .AcceptedRevision.Should().Be(3);
            var restore = lower with { ExpectedRevision = 3, OperationId = Guid.NewGuid(), TargetClassLevel = 3 };
            (await coordinator.EditAsync(id, restore, restore.Command, testContext.CancellationToken))!
                .AcceptedRevision.Should().Be(4);
            var restored = await ReadStored(id);
            BuildRules.Facts(new Ruleset().DeserializePersistedComposition(restored.Composition)).Advancement!
                .HitPointGains.Select(gain => gain.GainId).Should().Equal(savedFacts.HitPointGains.Select(gain => gain.GainId));
            var replay = await coordinator.EditAsync(id, request, request.Command, testContext.CancellationToken);
            replay!.AcceptedRevision.Should().Be(2);
            replay.State.Revision.Should().Be(4);
            (await ReadStored(id)).Should().Be(restored);
        }
        finally
        {
            accessor.HttpContext = previous;
        }
        using var current = await owner.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        var build = await current.Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken);
        build!.Revision.Should().Be(4);
        build.SheetReady.Should().BeTrue();
        build.Sheet!.Statistics.Single(item => item.Id == "hit-points").Value.Should().Be(25);
    }

    [TestMethod]
    public async Task PendingChoice_ReplaysBeforeRevisionAndResolvesOnRealConstitution()
    {
        using var owner = await SignIn("owner");
        var id = await Create(owner);
        await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(0, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        var request = new RecordCharacterChoiceRequest(1, Guid.NewGuid(), _selection, [_fighter]);
        var before = await ReadStored(id);
        var beforeReceipts = await ReadReceipts(id);
        var accepted = await Action(owner, id, "choices", request);
        accepted.AcceptedRevision.Should().Be(2);
        accepted.Revision.Should().Be(2);
        accepted.OperationId.Should().Be(request.OperationId);
        accepted.SheetReady.Should().BeFalse();
        accepted.Sheet.Should().BeNull();
        accepted.ReadinessIssues.Should().Contain(issue => issue.Code == "constitution-unresolved");
        var stored = await ReadStored(id);
        stored.Revision.Should().Be(2);
        stored.ReceiptCount.Should().Be(2);
        stored.Sheet.Should().BeNull();
        await AssertAcceptedReceipt(id, request, beforeReceipts, stored);
        var originalReceipt = (await ReadReceipts(id)).Single(receipt => receipt.OperationId == request.OperationId);
        before.Revision.Should().Be(1);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(stored.Composition));
        facts.Choices[_selection].Should().Equal(_fighter);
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
        using (var pendingOptions = await owner.GetAsync(OptionsPath(id, entry.EntryId, 20, 2), testContext.CancellationToken))
        {
            pendingOptions.StatusCode.Should().Be(HttpStatusCode.OK);
            using var options = JsonDocument.Parse(await pendingOptions.Content.ReadAsStringAsync(testContext.CancellationToken));
            options.RootElement.GetProperty("requiredNewGains").GetArrayLength().Should().Be(19);
        }
        (await ReadStored(id)).Should().Be(stored);

        var replay = await Action(owner, id, "choices", request);
        replay.AcceptedRevision.Should().Be(2);
        replay.Revision.Should().Be(2);
        replay.OperationId.Should().Be(request.OperationId);
        (await ReadStored(id)).Should().Be(stored);
        await AssertAcceptedReceipt(id, request, beforeReceipts, stored);

        var resolved = await Action(owner, id, "ability-scores",
            new AssignCharacterAbilitiesRequest(2, Guid.NewGuid(), new() { ["constitution"] = 10 }));
        resolved.AcceptedRevision.Should().Be(3);
        var after = await ReadStored(id);
        var afterReceipts = await ReadReceipts(id);
        var afterFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(after.Composition));
        var resolvedGain = afterFacts.Advancement!.HitPointGains.Should().ContainSingle().Subject;
        resolvedGain.GainId.Should().Be(gain.GainId);
        resolvedGain.State.Should().Be(FighterAdvancementFacts.HitPointGainState.Accepted);
        resolvedGain.ConstitutionModifierAtGain.Should().Be(0);
        resolvedGain.AcceptedBase.Should().Be(10);
        var lateReplay = await Action(owner, id, "choices", request);
        lateReplay.AcceptedRevision.Should().Be(2);
        lateReplay.Revision.Should().Be(3);
        lateReplay.OperationId.Should().NotBe(request.OperationId);
        (await ReadStored(id)).Should().Be(after);
        (await ReadReceipts(id)).Should().BeEquivalentTo(afterReceipts);
        afterReceipts.Single(receipt => receipt.OperationId == request.OperationId)
            .Should().Be(originalReceipt);

        var unresolvedAgain = await Action(owner, id, "ability-scores",
            new AssignCharacterAbilitiesRequest(3, Guid.NewGuid(), new()));
        unresolvedAgain.SheetReady.Should().BeFalse();
        unresolvedAgain.Sheet.Should().BeNull();
        var reset = await ReadStored(id);
        reset.Sheet.Should().BeNull();
        var retained = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(reset.Composition))
            .Advancement!.HitPointGains.Single();
        retained.Should().Be(resolvedGain);

        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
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
        var before = await ReadStored(id);
        var beforeReceipts = await ReadReceipts(id);
        var request = new RecordCharacterChoiceRequest(2, Guid.NewGuid(), _selection, [_fighter]);
        var result = await Action(owner, id, "choices", request);
        result.AcceptedRevision.Should().Be(3);
        result.Revision.Should().Be(3);
        result.OperationId.Should().Be(request.OperationId);
        var stored = await ReadStored(id);
        before.Revision.Should().Be(2);
        stored.Revision.Should().Be(3);
        stored.ReceiptCount.Should().Be(3);
        await AssertAcceptedReceipt(id, request, beforeReceipts, stored);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(stored.Composition));
        facts.Choices[_selection].Should().Equal(_fighter);
        var entry = facts.Advancement!.Entries.Should().ContainSingle().Subject;
        var gain = facts.Advancement!.HitPointGains.Should().ContainSingle().Subject;
        gain.EntryId.Should().Be(entry.EntryId);
        gain.State.Should().Be(FighterAdvancementFacts.HitPointGainState.Accepted);
        gain.ConstitutionModifierAtGain.Should().Be(2);
        gain.AcceptedBase.Should().Be(12);
    }

    [TestMethod]
    [DataRow("1.0.0")]
    [DataRow("1.3.0")]
    public async Task CommonBuildProjection_UsesOneOwnerScopedReadForTheReturnedRevision(string version)
    {
        await _host.DisposeAsync();
        var counter = new ReadCounter();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: services =>
        {
            services.RemoveAll<ICharacterEditStore>();
            services.AddScoped<ICharacterEditStore>(provider =>
                new CountingStore(ActivatorUtilities.CreateInstance<CharacterEditStore>(provider), counter));
        }))
            .Build();
        using var owner = await SignIn("owner");
        var id = await CreateForPin(owner, version);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var before = counter.Reads;
        using var response = await owner.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var build = await response.Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken);
        build!.Revision.Should().Be(1);
        build.Content.PackVersion.Should().Be(version);
        (counter.Reads - before).Should().Be(1);
    }

    [TestMethod]
    public async Task CapabilityCoordinator_PreservesOwnerReceiptAndRevisionSemantics()
    {
        using var owner = await SignIn("owner");
        var id = await Create(owner);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var initial = await ReadStored(id);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(initial.Composition));
        var entryId = Guid.Parse(facts.Advancement!.Entries.Single().EntryId);
        Guid ownerId;
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var characterId = new CharacterId(id);
            ownerId = (await context.Set<Character>().SingleAsync(character => character.Id == characterId,
                testContext.CancellationToken)).OwnerId;
        }

        using var scope = _host.Services.CreateScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var previousContext = accessor.HttpContext;
        accessor.HttpContext = OwnedContext(ownerId);
        try
        {
            var coordinator = scope.ServiceProvider.GetRequiredService<ICharacterCapabilityEditCoordinator>();
            var content = new CharacterContentBinding("srd-5.2.1-f05", "1.0.0", "srd521:character:default");
            FighterAdvancementLifecycle.FixedGainIntent[] gains =
            [
                new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed),
                new(3, FighterAdvancementFacts.HitPointGainMethod.Fixed)
            ];
            var request = new SyntheticLevelRequest(1, Guid.NewGuid(), content, entryId, 3, gains);
            var invalidRequests = new[]
            {
                request with { OperationId = Guid.NewGuid(), TargetClassLevel = 0 },
                request with { OperationId = Guid.NewGuid(), EntryId = Guid.Empty },
                request with { OperationId = Guid.NewGuid(), NewGains = [gains[0]] },
                request with { OperationId = Guid.NewGuid(), NewGains = [gains[0], gains[0]] }
            };
            foreach (var invalid in invalidRequests)
            {
                Func<Task> edit = async () => await coordinator.EditAsync(
                    id, invalid, invalid.Command, testContext.CancellationToken);
                (await edit.Should().ThrowAsync<FighterLevelEditException>()).Which.Kind
                    .Should().Be(FighterLevelEditException.FailureKind.InvalidInput);
                (await ReadStored(id)).Should().Be(initial);
            }

            var missingEntry = request with { OperationId = Guid.NewGuid(), EntryId = Guid.NewGuid() };
            Func<Task> unavailable = async () => await coordinator.EditAsync(
                id, missingEntry, missingEntry.Command, testContext.CancellationToken);
            (await unavailable.Should().ThrowAsync<FighterLevelEditException>()).Which.Kind
                .Should().Be(FighterLevelEditException.FailureKind.EntryUnavailable);
            (await ReadStored(id)).Should().Be(initial);

            var staleInvalid = invalidRequests[0] with { ExpectedRevision = 0 };
            Func<Task> staleBeforeValidation = async () => await coordinator.EditAsync(
                id, staleInvalid, staleInvalid.Command, testContext.CancellationToken);
            (await staleBeforeValidation.Should().ThrowAsync<CharacterCapabilityEditConflictException>()).Which.Code
                .Should().Be("character.stale-revision");
            (await ReadStored(id)).Should().Be(initial);

            var accepted = await coordinator.EditAsync(id, request, request.Command, testContext.CancellationToken);
            accepted.Should().NotBeNull();
            accepted!.AcceptedRevision.Should().Be(2);
            accepted.State.Revision.Should().Be(2);
            (await ReadStored(id)).ReceiptCount.Should().Be(2);

            var lowered = request with { ExpectedRevision = 2, OperationId = Guid.NewGuid(), TargetClassLevel = 2, NewGains = [] };
            (await coordinator.EditAsync(id, lowered, lowered.Command, testContext.CancellationToken))!.AcceptedRevision.Should().Be(3);
            var replay = await coordinator.EditAsync(id, request, request.Command, testContext.CancellationToken);
            replay!.AcceptedRevision.Should().Be(2);
            replay.State.Revision.Should().Be(3);
            var changed = request with { TargetClassLevel = 2 };
            Func<Task> reuse = async () => await coordinator.EditAsync(id, changed, changed.Command, testContext.CancellationToken);
            (await reuse.Should().ThrowAsync<CharacterCapabilityEditConflictException>()).Which.Code
                .Should().Be("character.operation-id-reuse");
            var invalidReuse = request with { ExpectedRevision = -1 };
            Func<Task> reuseWithInvalidRevision = async () => await coordinator.EditAsync(
                id, invalidReuse, invalidReuse.Command, testContext.CancellationToken);
            (await reuseWithInvalidRevision.Should().ThrowAsync<CharacterCapabilityEditConflictException>()).Which.Code
                .Should().Be("character.operation-id-reuse");
            var nullPinReuse = request with { ExpectedContent = null! };
            Func<Task> reuseWithNullPin = async () => await coordinator.EditAsync(
                id, nullPinReuse, nullPinReuse.Command, testContext.CancellationToken);
            (await reuseWithNullPin.Should().ThrowAsync<CharacterCapabilityEditConflictException>()).Which.Code
                .Should().Be("character.operation-id-reuse");
            var stale = lowered with { OperationId = Guid.NewGuid() };
            Func<Task> staleEdit = async () => await coordinator.EditAsync(id, stale, stale.Command, testContext.CancellationToken);
            (await staleEdit.Should().ThrowAsync<CharacterCapabilityEditConflictException>()).Which.Code
                .Should().Be("character.stale-revision");
            var wrongPin = lowered with
            {
                ExpectedRevision = 3, OperationId = Guid.NewGuid(),
                ExpectedContent = new("srd-5.2.1-f05", "1.1.0", "srd521:character:default")
            };
            Func<Task> wrongContent = async () => await coordinator.EditAsync(id, wrongPin, wrongPin.Command, testContext.CancellationToken);
            (await wrongContent.Should().ThrowAsync<CharacterCapabilityEditConflictException>()).Which.Code
                .Should().Be("character.content-changed");
            accessor.HttpContext = OwnedContext(Guid.NewGuid());
            (await coordinator.EditAsync(id, request, request.Command, testContext.CancellationToken)).Should().BeNull();
            (await ReadStored(id)).ReceiptCount.Should().Be(3);
        }
        finally
        {
            accessor.HttpContext = previousContext;
        }
    }

    [TestMethod]
    [DataRow("1.0.0")]
    [DataRow("1.3.0")]
    public async Task CapabilityReplay_ValidatesTheFreshReturnedSnapshotBeforeReportingTheReceipt(string version)
    {
        await _host.DisposeAsync();
        var guard = new PolicyValidationGuard();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: services =>
        {
            var descriptor = services.Single(service => service.ServiceType == typeof(ICharacterBuildPolicyResolver));
            var implementation = descriptor.ImplementationType!;
            services.Remove(descriptor);
            services.AddSingleton<ICharacterBuildPolicyResolver>(provider => new GuardedPolicyResolver(
                (ICharacterBuildPolicyResolver)ActivatorUtilities.CreateInstance(provider, implementation), guard));
        }))
            .Build();
        using var owner = await SignIn("owner");
        var id = await CreateForPin(owner, version);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var initial = await ReadStored(id);
        var entryId = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition(initial.Composition))
            .Advancement!.Entries.Single().EntryId);
        Guid ownerId;
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var characterId = new CharacterId(id);
            ownerId = (await context.Set<Character>().SingleAsync(character => character.Id == characterId,
                testContext.CancellationToken)).OwnerId;
        }

        using var scope = _host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = OwnedContext(ownerId);
        var coordinator = scope.ServiceProvider.GetRequiredService<ICharacterCapabilityEditCoordinator>();
        var request = new SyntheticLevelRequest(1, Guid.NewGuid(),
            new("srd-5.2.1-f05", version, "srd521:character:default"), entryId, 2,
            [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed)]);
        (await coordinator.EditAsync(id, request, request.Command, testContext.CancellationToken))!.AcceptedRevision.Should().Be(2);
        var accepted = await ReadStored(id);
        guard.FailSecondValidation();
        Func<Task> replay = async () => await coordinator.EditAsync(id, request, request.Command, testContext.CancellationToken);
        await replay.Should().ThrowAsync<CharacterContentUnavailableException>();
        (await ReadStored(id)).Should().Be(accepted);
        var recovered = await coordinator.EditAsync(id, request, request.Command, testContext.CancellationToken);
        recovered!.AcceptedRevision.Should().Be(2);
        recovered.State.Revision.Should().Be(2);
        (await ReadStored(id)).Should().Be(accepted);
    }

    [TestMethod]
    [DataRow("identical")]
    [DataRow("different-operation")]
    [DataRow("reused-operation")]
    public async Task CapabilityCoordinator_ConcurrentCandidatesHaveOneAtomicWinner(string scenario)
    {
        using var owner = await SignIn("owner");
        var id = await Create(owner);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var initial = await ReadStored(id);
        var entryId = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition(initial.Composition))
            .Advancement!.Entries.Single().EntryId);
        Guid ownerId;
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var characterId = new CharacterId(id);
            ownerId = (await context.Set<Character>().SingleAsync(character => character.Id == characterId,
                testContext.CancellationToken)).OwnerId;
        }

        await UseGatedStore();
        var content = new CharacterContentBinding("srd-5.2.1-f05", "1.0.0", "srd521:character:default");
        var first = new SyntheticLevelRequest(1, Guid.NewGuid(), content, entryId, 3,
        [
            new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed),
            new(3, FighterAdvancementFacts.HitPointGainMethod.Fixed)
        ]);
        var second = scenario switch
        {
            "identical" => first,
            "different-operation" => first with { OperationId = Guid.NewGuid() },
            "reused-operation" => first with { TargetClassLevel = 2, NewGains = [first.NewGains[0]] },
            _ => throw new InvalidOperationException()
        };

        async Task<(CharacterCapabilityEditResult? Result, CharacterCapabilityEditConflictException? Conflict)> Run(
            SyntheticLevelRequest request)
        {
            using var scope = _host.Services.CreateScope();
            scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = OwnedContext(ownerId);
            var coordinator = scope.ServiceProvider.GetRequiredService<ICharacterCapabilityEditCoordinator>();
            try
            {
                return (await coordinator.EditAsync(id, request, request.Command, testContext.CancellationToken), null);
            }
            catch (CharacterCapabilityEditConflictException conflict)
            {
                return (null, conflict);
            }
        }

        var firstTask = Run(first);
        var secondTask = Run(second);
        await _gate!.BothCandidates.Task.WaitAsync(TimeSpan.FromSeconds(20), testContext.CancellationToken);
        _gate.Release.TrySetResult();
        var results = await Task.WhenAll(firstTask, secondTask);
        var stored = await ReadStored(id);
        stored.Revision.Should().Be(2);
        stored.ReceiptCount.Should().Be(2);
        if (scenario == "identical")
        {
            results.Should().OnlyContain(result => result.Conflict == null
                && result.Result != null && result.Result.AcceptedRevision == 2);
        }
        else
        {
            results.Count(result => result.Result?.AcceptedRevision == 2).Should().Be(1);
            results.Single(result => result.Conflict != null).Conflict!.Code.Should().Be(
                scenario == "reused-operation" ? "character.operation-id-reuse" : "character.stale-revision");
        }

        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(stored.Composition)).Advancement!;
        if (scenario == "reused-operation")
        {
            facts.Entries.Single().ClassLevel.Should().BeOneOf(2, 3);
        }
        else
        {
            facts.Entries.Single().ClassLevel.Should().Be(3);
        }
        facts.HitPointGains.Should().HaveCount(facts.Entries.Single().ClassLevel);
    }

    private static DefaultHttpContext OwnedContext(Guid ownerId)
    {
        return new()
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, ownerId.ToString("D"))], "SyntheticCapabilityTest"))
        };
    }

    private sealed record SyntheticLevelRequest(
        long ExpectedRevision, Guid OperationId, CharacterContentBinding ExpectedContent,
        Guid EntryId, int TargetClassLevel, IReadOnlyList<FighterAdvancementLifecycle.FixedGainIntent> NewGains)
        : ICharacterCapabilityEditRequest
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public FighterLevelCommand Command => new(EntryId, TargetClassLevel, NewGains);
    }

    [TestMethod]
    [DataRow("1.0.0")]
    [DataRow("1.3.0")]
    public async Task RejectedAndUnauthorizedChoices_LeaveAllFactsAndReceiptsUnchanged(string version)
    {
        if (version == "1.3.0")
        {
            await _host.DisposeAsync();
            _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        }
        using var owner = await SignIn("owner");
        using var other = await SignIn("other");
        var id = await CreateForPin(owner, version);
        var before = await ReadStored(id);
        var beforeReceipts = await ReadReceipts(id);
        var valid = new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]);
        using (var hidden = await Write(other, $"/api/characters/{id}/choices", valid))
        {
            hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        (await ReadStored(id)).Should().Be(before);
        (await ReadReceipts(id)).Should().BeEquivalentTo(beforeReceipts);
        using (var anonymous = _host.CreateBrowserClient())
        using (var unauthenticated = await anonymous.PostAsJsonAsync($"/api/characters/{id}/choices", valid, testContext.CancellationToken))
        {
            unauthenticated.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        (await ReadStored(id)).Should().Be(before);
        (await ReadReceipts(id)).Should().BeEquivalentTo(beforeReceipts);
        using (var invalid = await Write(owner, $"/api/characters/{id}/choices", valid with { Answers = ["not-an-option"] }))
        {
            invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        (await ReadStored(id)).Should().Be(before);
        (await ReadReceipts(id)).Should().BeEquivalentTo(beforeReceipts);
        using (var stale = await Write(owner, $"/api/characters/{id}/choices", valid with { ExpectedRevision = 1 }))
        {
            stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        (await ReadStored(id)).Should().Be(before);
        (await ReadReceipts(id)).Should().BeEquivalentTo(beforeReceipts);

        var response = await Action(owner, id, "choices", valid);
        response.AcceptedRevision.Should().Be(1);
        response.Revision.Should().Be(1);
        response.OperationId.Should().Be(valid.OperationId);
        var accepted = await ReadStored(id);
        await AssertAcceptedReceipt(id, valid, beforeReceipts, accepted);
        var acceptedReceipts = await ReadReceipts(id);
        using (var changed = await Write(owner, $"/api/characters/{id}/choices", valid with { Answers = [] }))
        {
            changed.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        (await ReadStored(id)).Should().Be(accepted);
        (await ReadReceipts(id)).Should().BeEquivalentTo(acceptedReceipts);
        var removeRequest = new RecordCharacterChoiceRequest(1, Guid.NewGuid(), _selection, []);
        using (var remove = await Write(owner, $"/api/characters/{id}/choices",
            removeRequest))
        {
            remove.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        (await ReadStored(id)).Should().Be(accepted);
        (await ReadReceipts(id)).Should().BeEquivalentTo(acceptedReceipts);
        acceptedReceipts.Should().NotContain(receipt => receipt.OperationId == removeRequest.OperationId);
    }

    [TestMethod]
    [DataRow("1.0.0")]
    [DataRow("1.3.0")]
    public async Task ConcurrentIdenticalOperation_HasOneReceiptAndOneStableEntry(string version)
    {
        await UseGatedStore();
        using var owner = await SignIn("owner");
        var id = await CreateForPin(owner, version);
        var before = await ReadStored(id);
        var beforeReceipts = await ReadReceipts(id);
        var request = new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]);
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
                result.Revision.Should().Be(1);
                result.OperationId.Should().Be(request.OperationId);
            }
        }

        var stored = await ReadStored(id);
        stored.Revision.Should().Be(1);
        before.Revision.Should().Be(0);
        stored.ReceiptCount.Should().Be(1);
        await AssertAcceptedReceipt(id, request, beforeReceipts, stored);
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
    [DataRow("1.0.0")]
    [DataRow("1.3.0")]
    public async Task ConcurrentDifferentOperations_OneWinsWithoutPartialMutation(string version)
    {
        await UseGatedStore();
        using var owner = await SignIn("owner");
        var id = await CreateForPin(owner, version);
        var before = await ReadStored(id);
        var beforeReceipts = await ReadReceipts(id);
        var first = new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]);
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
            var winnerIndex = Array.FindIndex(responses, response => response.StatusCode == HttpStatusCode.OK);
            var winner = winnerIndex == 0 ? first : second;
            var loser = winnerIndex == 0 ? second : first;
            var result = (await responses[winnerIndex].Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken))!;
            result.AcceptedRevision.Should().Be(1);
            result.Revision.Should().Be(1);
            result.OperationId.Should().Be(winner.OperationId);
            var winningState = await ReadStored(id);
            await AssertAcceptedReceipt(id, winner, beforeReceipts, winningState);
            (await ReadReceipts(id)).Should().NotContain(receipt => receipt.OperationId == loser.OperationId);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }

        var stored = await ReadStored(id);
        stored.Revision.Should().Be(1);
        before.Revision.Should().Be(0);
        stored.ReceiptCount.Should().Be(1);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(stored.Composition));
        facts.Choices[_selection].Should().Equal(_fighter);
        facts.Advancement!.Entries.Should().ContainSingle();
        facts.Advancement.HitPointGains.Should().ContainSingle();
        facts.Receipts.Should().BeEmpty();
        _gate.CandidateEntries.Should().HaveCount(2).And.OnlyHaveUniqueItems();
        _gate.CandidateEntries.Should().Contain(facts.Advancement.Entries[0].EntryId);
    }

    [TestMethod]
    [DataRow("1.0.0")]
    [DataRow("1.3.0")]
    public async Task PreAcceptanceFailure_DoesNotPersistCandidate(string version)
    {
        await UseGatedStore(fail: true);
        using var owner = await SignIn("owner");
        var id = await CreateForPin(owner, version);
        var before = await ReadStored(id);
        var beforeReceipts = await ReadReceipts(id);
        var request = new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]);
        using var response = await Write(owner, $"/api/characters/{id}/choices",
            request);
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await ReadStored(id)).Should().Be(before);
        (await ReadReceipts(id)).Should().BeEquivalentTo(beforeReceipts);
        beforeReceipts.Should().NotContain(receipt => receipt.OperationId == request.OperationId);
    }

    [TestMethod]
    [DataRow("1.0.0")]
    [DataRow("1.3.0")]
    public async Task AcceptanceTransactionFailure_RollsBackChoiceEntryGainAndReceipt(string version)
    {
        await _host.DisposeAsync();
        var failure = new CharacterPersistenceTests.FailingInsertInterceptor();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: services =>
            services.ConfigureDbContext<CharactersContext>((_, options) => options.AddInterceptors(failure))))
            .Build();
        using var owner = await SignIn("owner");
        var id = await CreateForPin(owner, version);
        var before = await ReadStored(id);
        var beforeReceipts = await ReadReceipts(id);
        var request = new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]);

        failure.FailNextInsert = true;
        using var response = await Write(owner, $"/api/characters/{id}/choices", request);

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        failure.FailNextInsert.Should().BeFalse();
        var after = await ReadStored(id);
        after.Should().Be(before);
        (await ReadReceipts(id)).Should().BeEquivalentTo(beforeReceipts);
        beforeReceipts.Should().NotContain(receipt => receipt.OperationId == request.OperationId);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(after.Composition));
        facts.Choices.Should().NotContainKey(_selection);
        facts.Advancement!.Entries.Should().BeEmpty();
        facts.Advancement.HitPointGains.Should().BeEmpty();

        var retry = await Action(owner, id, "choices", request);
        retry.AcceptedRevision.Should().Be(1);
        retry.Revision.Should().Be(1);
        retry.OperationId.Should().Be(request.OperationId);
        var accepted = await ReadStored(id);
        accepted.Revision.Should().Be(1);
        accepted.ReceiptCount.Should().Be(1);
        await AssertAcceptedReceipt(id, request, beforeReceipts, accepted);
    }

    [TestMethod]
    [DataRow("1.0.0")]
    [DataRow("1.3.0")]
    public async Task CalculationFailure_LeavesAcceptedChoiceAndReceiptDurable(string version)
    {
        await _host.DisposeAsync();
        var calculation = new ControlledCharacterCalculation(fail: true);
        calculation.Release.TrySetResult();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: services => services.AddSingleton<ICharacterSheetCalculation>(calculation)))
            .Build();
        using var owner = await SignIn("owner");
        var id = await CreateForPin(owner, version);
        var before = await ReadStored(id);
        var beforeReceipts = await ReadReceipts(id);
        var request = new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]);
        var response = await Action(owner, id, "choices", request);
        response.Status.Should().Be("failed");
        response.AcceptedRevision.Should().Be(1);
        response.Revision.Should().Be(1);
        response.OperationId.Should().Be(request.OperationId);
        response.Sheet.Should().BeNull();
        var stored = await ReadStored(id);
        stored.Revision.Should().Be(1);
        before.Revision.Should().Be(0);
        stored.ReceiptCount.Should().Be(1);
        await AssertAcceptedReceipt(id, request, beforeReceipts, stored, failed: true);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(stored.Composition));
        facts.Choices[_selection].Should().Equal(_fighter);
        facts.Advancement!.Entries.Should().ContainSingle();
        facts.Advancement.HitPointGains.Should().ContainSingle();
        var replay = await Action(owner, id, "choices", request);
        replay.AcceptedRevision.Should().Be(1);
        replay.Revision.Should().Be(1);
        replay.OperationId.Should().Be(request.OperationId);
        (await ReadStored(id)).Should().Be(stored);
        await AssertAcceptedReceipt(id, request, beforeReceipts, stored, failed: true);
    }

    [TestMethod]
    [DataRow("1.0.0")]
    [DataRow("1.3.0")]
    public async Task PreclaimedBackgroundPackage_SurvivesInitialFighterChoiceAndReplay(string version)
    {
        if (version == "1.3.0")
        {
            await _host.DisposeAsync();
            _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        }

        using var owner = await SignIn("owner");
        var id = await CreateForPin(owner, version);
        var state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            0, Guid.NewGuid(), "srd521:character:default/background", ["srd521:background:soldier"]));
        var gaming = state.Selections.Single(item => item.Id.EndsWith("/gaming-set", StringComparison.Ordinal));
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), gaming.Id, ["srd521:gaming-set:dice"]));
        var equipment = state.Selections.Single(item => item.Id.EndsWith("/equipment", StringComparison.Ordinal));
        var package = equipment.Options.Single(item => item.Id.EndsWith(":a", StringComparison.Ordinal));
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), equipment.Id, [package.Id]));
        var claim = new ClaimCharacterEquipmentRequest(state.Revision, Guid.NewGuid(), equipment.Id);
        var beforeClaimReceipts = await ReadReceipts(id);
        state = await Action(owner, id, "equipment-claims", claim);
        state.AcceptedRevision.Should().Be(claim.ExpectedRevision + 1);
        state.Revision.Should().Be(claim.ExpectedRevision + 1);
        state.OperationId.Should().Be(claim.OperationId);
        var before = await ReadStored(id);
        await AssertAcceptedReceipt(id, claim, beforeClaimReceipts, before);
        var beforeReceipts = await ReadReceipts(id);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(before.Composition));
        facts.Choices.Should().NotContainKey(_selection);
        facts.Advancement!.Entries.Should().BeEmpty();
        facts.Advancement.HitPointGains.Should().BeEmpty();
        var originalPackage = facts.Receipts.Should().ContainSingle().Subject;
        originalPackage.SelectionId.Should().Be(equipment.Id);
        originalPackage.OptionId.Should().Be(package.Id);
        originalPackage.Items.Should().NotBeEmpty();
        originalPackage.Items.Select(item => item.Id).Should().OnlyHaveUniqueItems();
        var originalClaimReceipt = beforeReceipts.Single(receipt => receipt.OperationId == claim.OperationId);

        var choice = new RecordCharacterChoiceRequest(before.Revision, Guid.NewGuid(), _selection, [_fighter]);
        var accepted = await Action(owner, id, "choices", choice);
        accepted.AcceptedRevision.Should().Be(before.Revision + 1);
        accepted.Revision.Should().Be(before.Revision + 1);
        accepted.OperationId.Should().Be(choice.OperationId);
        var saved = await ReadStored(id);
        await AssertAcceptedReceipt(id, choice, beforeReceipts, saved);
        var savedReceipts = await ReadReceipts(id);
        savedReceipts.Single(receipt => receipt.OperationId == claim.OperationId).Should().Be(originalClaimReceipt);
        var savedFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(saved.Composition));
        savedFacts.Choices[_selection].Should().Equal(_fighter);
        var entry = savedFacts.Advancement!.Entries.Should().ContainSingle().Subject;
        var gain = savedFacts.Advancement.HitPointGains.Should().ContainSingle().Subject;
        gain.EntryId.Should().Be(entry.EntryId);
        savedFacts.Receipts.Should().ContainSingle().Which.Should().BeEquivalentTo(originalPackage);

        var replay = await Action(owner, id, "choices", choice);
        replay.AcceptedRevision.Should().Be(before.Revision + 1);
        replay.Revision.Should().Be(saved.Revision);
        replay.OperationId.Should().Be(choice.OperationId);
        (await ReadStored(id)).Should().Be(saved);
        (await ReadReceipts(id)).Should().BeEquivalentTo(savedReceipts);
        var replayFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition));
        replayFacts.Receipts.Should().ContainSingle().Which.Should().BeEquivalentTo(originalPackage);
        replayFacts.Advancement!.Entries.Should().ContainSingle().Which.EntryId.Should().Be(entry.EntryId);
        replayFacts.Advancement.HitPointGains.Should().ContainSingle().Which.GainId.Should().Be(gain.GainId);
    }

    [TestMethod]
    public async Task SuccessorLevelCalculationFailureRemainsDurableAcrossRestartAndReplay()
    {
        await _host.DisposeAsync();
        var calculation = new ControlledCharacterCalculation(fail: true);
        calculation.Release.TrySetResult();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: services =>
        {
            AddSuccessorFixture(services);
            services.AddSingleton<ICharacterSheetCalculation>(calculation);
        }))
            .Build();
        using var owner = await SignIn("owner");
        var id = await CreateSuccessor(owner);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var initial = await ReadStored(id);
        var entryId = Guid.Parse(BuildRules.Facts(new Ruleset().DeserializePersistedComposition(initial.Composition))
            .Advancement!.Entries.Single().EntryId);
        Guid ownerId;
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            ownerId = (await context.Set<Character>().SingleAsync(
                character => character.Id == new CharacterId(id), testContext.CancellationToken)).OwnerId;
        }

        var request = new SyntheticLevelRequest(1, Guid.NewGuid(),
            new("srd-5.2.1-f05", "1.1.0", "srd521:character:default"), entryId, 3,
            [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed),
             new(3, FighterAdvancementFacts.HitPointGainMethod.Fixed)]);
        using (var scope = _host.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = OwnedContext(ownerId);
            var coordinator = scope.ServiceProvider.GetRequiredService<ICharacterCapabilityEditCoordinator>();
            var accepted = await coordinator.EditAsync(id, request, request.Command, testContext.CancellationToken);
            accepted!.AcceptedRevision.Should().Be(2);
            accepted.State.Revision.Should().Be(2);
            accepted.State.Status.Should().Be("failed");
        }
        var saved = await ReadStored(id);
        saved.Revision.Should().Be(2);
        saved.ReceiptCount.Should().Be(2);
        saved.Sheet.Should().BeNull();
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(saved.Composition)).Advancement!;
        facts.Version.Should().Be(4);
        facts.Entries.Single().ClassLevel.Should().Be(3);
        facts.HitPointGains.Should().HaveCount(3);

        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        using var response = await reopened.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        var view = await response.Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken);
        view!.Content.PackVersion.Should().Be("1.1.0");
        view.Revision.Should().Be(2);
        view.Status.Should().Be("failed");
        view.Sheet.Should().BeNull();
        using (var current = await reopened.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken))
        {
            current.StatusCode.Should().Be(HttpStatusCode.OK, await current.Content.ReadAsStringAsync(testContext.CancellationToken));
            using var json = JsonDocument.Parse(await current.Content.ReadAsStringAsync(testContext.CancellationToken));
            json.RootElement.GetProperty("build").GetProperty("revision").GetInt64().Should().Be(2);
            json.RootElement.GetProperty("partialResults").GetProperty("calculationStatus").GetString().Should().Be("failed");
            json.RootElement.GetProperty("partialResults").GetProperty("statistics").ValueKind.Should().Be(JsonValueKind.Null);
        }
        using (var scope = _host.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = OwnedContext(ownerId);
            var coordinator = scope.ServiceProvider.GetRequiredService<ICharacterCapabilityEditCoordinator>();
            var replay = await coordinator.EditAsync(id, request, request.Command, testContext.CancellationToken);
            replay!.AcceptedRevision.Should().Be(2);
            replay.State.Revision.Should().Be(2);
            replay.State.Status.Should().Be("failed");
        }
        (await ReadStored(id)).Should().Be(saved);
    }

    [TestMethod]
    public async Task OldPinnedChoice_RetainsExistingFactsWithoutAdvancement()
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: AddSuccessorAndReferenceFixture))
            .Build();
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1", PackVersion = "0.2.0",
            CharacterElementId = "srd521:character:default"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        var result = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        result.AcceptedRevision.Should().Be(1);
        result.Content.PackId.Should().Be("srd-5.2.1");
        result.Content.PackVersion.Should().Be("0.2.0");
        var stored = await ReadStored(id);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(stored.Composition));
        facts.Choices[_selection].Should().Equal(_fighter);
        facts.Advancement.Should().BeNull();
        stored.ReceiptCount.Should().Be(1);
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: AddSuccessorAndReferenceFixture))
            .Build();
        using var reopened = await SignIn("owner");
        using var read = await reopened.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        read.StatusCode.Should().Be(HttpStatusCode.OK, await read.Content.ReadAsStringAsync(testContext.CancellationToken));
        var afterRestart = (await read.Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken))!;
        afterRestart.Content.PackId.Should().Be("srd-5.2.1");
        afterRestart.Content.PackVersion.Should().Be("0.2.0");
        (await ReadStored(id)).Should().Be(stored);
    }

    [TestMethod]
    [DataRow("1.0.0")]
    [DataRow("1.3.0")]
    public async Task AdvancementOptions_RequiresOwnerPinRevisionAndExplicitValidQueryWithoutMutation(string version)
    {
        if (version == "1.3.0")
        {
            await _host.DisposeAsync();
            _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        }
        using var owner = await SignIn("owner");
        using var other = await SignIn("other");
        using var anonymous = _host.CreateBrowserClient();
        var id = await CreateForPin(owner, version);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var before = await ReadStored(id);
        var entry = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(before.Composition))
            .Advancement!.Entries.Single();
        string PathFor(string entryId, int target, long revision) =>
            OptionsPath(id, entryId, target, revision).Replace("expectedPackVersion=1.0.0",
                $"expectedPackVersion={version}", StringComparison.Ordinal);
        var path = PathFor(entry.EntryId, 20, 1);
        using (var response = await owner.GetAsync(path, testContext.CancellationToken))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            response.Headers.CacheControl!.NoStore.Should().BeTrue();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            var root = json.RootElement;
            root.GetProperty("sourceRevision").GetInt64().Should().Be(1);
            root.GetProperty("sourceContent").GetProperty("packId").GetString().Should().Be("srd-5.2.1-f05");
            root.GetProperty("sourceContent").GetProperty("packVersion").GetString().Should().Be(version);
            root.GetProperty("capabilityId").GetString().Should().Be("character-advancement");
            root.GetProperty("capabilityVersion").GetInt32().Should().Be(1);
            root.GetProperty("entryId").GetString().Should().Be(entry.EntryId);
            root.GetProperty("currentClassLevel").GetInt32().Should().Be(1);
            root.GetProperty("targetClassLevel").GetInt32().Should().Be(20);
            root.GetProperty("restoredClassLevels").GetArrayLength().Should().Be(0);
            var gains = root.GetProperty("requiredNewGains").EnumerateArray().ToArray();
            gains.Select(gain => gain.GetProperty("classLevel").GetInt32()).Should().Equal(Enumerable.Range(2, 19));
            foreach (var gain in gains)
            {
                var method = gain.GetProperty("methods").EnumerateArray().Single();
                method.GetProperty("method").GetString().Should().Be("fixed");
                method.GetProperty("label").GetString().Should().Be("Fixed");
                method.GetProperty("rawInput").GetInt32().Should().Be(6);
            }
        }

        using (var response = await anonymous.GetAsync(path, testContext.CancellationToken))
        {
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        using (var response = await other.GetAsync($"/api/characters/{id}/advancement/options", testContext.CancellationToken))
        {
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        await AssertOptionsProblem(owner, PathFor(entry.EntryId, 20, 0), HttpStatusCode.Conflict, "character.stale-revision");
        await AssertOptionsProblem(owner, path.Replace($"expectedPackVersion={version}", "expectedPackVersion=0.2.0"),
            HttpStatusCode.Conflict, "character.content-changed");
        await AssertOptionsProblem(owner, PathFor(Guid.NewGuid().ToString(), 20, 1),
            HttpStatusCode.Conflict, "character.entry-unavailable");
        await AssertOptionsProblem(owner, PathFor(entry.EntryId, 21, 1),
            HttpStatusCode.BadRequest, "character.invalid-advancement-options");
        await AssertOptionsProblem(owner, PathFor(Guid.Empty.ToString(), 2, 1),
            HttpStatusCode.BadRequest, "character.invalid-advancement-options");
        await AssertOptionsProblem(owner, PathFor(entry.EntryId, 2, -1),
            HttpStatusCode.BadRequest, "character.invalid-advancement-options");
        await AssertOptionsProblem(owner, path + "&entryId=" + entry.EntryId,
            HttpStatusCode.BadRequest, "character.invalid-advancement-options");
        await AssertOptionsProblem(owner, $"/api/characters/{id}/advancement/options",
            HttpStatusCode.BadRequest, "character.invalid-advancement-options");
        (await ReadStored(id)).Should().Be(before);
    }

    [TestMethod]
    public async Task AdvancementOptions_SeparatesDormantRestorationFromNeverAttainedLevels()
    {
        using var owner = await SignIn("owner");
        var id = await Create(owner);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        await using var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken);
        var record = await context.Set<CharacterBuildRecord>().SingleAsync(row => row.CharacterId == new CharacterId(id),
            testContext.CancellationToken);
        var composition = (CharacterComposition)new Ruleset().DeserializePersistedComposition(record.Composition);
        var facts = BuildRules.Facts(composition);
        var advancement = facts.Advancement!;
        var entry = advancement.Entries.Single() with { ClassLevel = 2 };
        var gains = advancement.HitPointGains.Concat(Enumerable.Range(2, 2).Select(level =>
            new FighterAdvancementFacts.HitPointGain(Guid.NewGuid().ToString(), entry.EntryId, level,
                FighterAdvancementFacts.HitPointGainRole.ClassLevelGain, FighterAdvancementFacts.HitPointGainMethod.Fixed,
                6, FighterAdvancementFacts.HitPointGainState.Pending, null, null))).ToArray();
        var retained = new FighterAdvancementFacts(1, [entry], advancement.ClassChoices, gains);
        var fixture = new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, retained);
        record.Composition = JsonSerializer.Serialize(new CharacterComposition(composition.Build, fixture));
        await context.SaveChangesAsync(testContext.CancellationToken);
        var before = await ReadStored(id);

        using var response = await owner.GetAsync(OptionsPath(id, entry.EntryId, 5, 1), testContext.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        json.RootElement.GetProperty("restoredClassLevels").EnumerateArray().Select(value => value.GetInt32()).Should().Equal(3);
        json.RootElement.GetProperty("requiredNewGains").EnumerateArray()
            .Select(gain => gain.GetProperty("classLevel").GetInt32()).Should().Equal(4, 5);
        using var reduction = await owner.GetAsync(OptionsPath(id, entry.EntryId, 1, 1), testContext.CancellationToken);
        using var reductionJson = JsonDocument.Parse(await reduction.Content.ReadAsStringAsync(testContext.CancellationToken));
        reduction.StatusCode.Should().Be(HttpStatusCode.OK);
        reductionJson.RootElement.GetProperty("restoredClassLevels").GetArrayLength().Should().Be(0);
        reductionJson.RootElement.GetProperty("requiredNewGains").GetArrayLength().Should().Be(0);
        using var restore = await owner.GetAsync(OptionsPath(id, entry.EntryId, 3, 1), testContext.CancellationToken);
        restore.StatusCode.Should().Be(HttpStatusCode.OK);
        using var restoreJson = JsonDocument.Parse(await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
        restoreJson.RootElement.GetProperty("restoredClassLevels").EnumerateArray()
            .Select(value => value.GetInt32()).Should().Equal(3);
        restoreJson.RootElement.GetProperty("requiredNewGains").GetArrayLength().Should().Be(0);
        (await ReadStored(id)).Should().Be(before);
    }

    [TestMethod]
    public async Task AdvancementOptions_OpenApiDeclaresRequiredTypedParametersAndResponse()
    {
        using var client = _host.CreateBrowserClient();
        using var json = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json", testContext.CancellationToken));
        var operation = json.RootElement.GetProperty("paths")
            .GetProperty("/api/characters/{characterId}/advancement/options").GetProperty("get");
        var parameters = operation.GetProperty("parameters").EnumerateArray()
            .Where(item => item.GetProperty("in").GetString() == "query").ToArray();
        parameters.Should().HaveCount(6);
        foreach (var parameter in parameters)
        {
            parameter.GetProperty("required").GetBoolean().Should().BeTrue();
        }

        parameters.Single(item => item.GetProperty("name").GetString() == "entryId")
            .GetProperty("schema").GetProperty("format").GetString().Should().Be("uuid");
        parameters.Single(item => item.GetProperty("name").GetString() == "expectedRevision")
            .GetProperty("schema").GetProperty("format").GetString().Should().Be("int64");
        parameters.Single(item => item.GetProperty("name").GetString() == "targetClassLevel")
            .GetProperty("schema").GetProperty("minimum").GetInt32().Should().Be(1);
        parameters.Single(item => item.GetProperty("name").GetString() == "targetClassLevel")
            .GetProperty("schema").GetProperty("maximum").GetInt32().Should().Be(20);
        var responses = operation.GetProperty("responses");
        foreach (var status in new[] { "200", "400", "401", "404", "409" })
        {
            responses.TryGetProperty(status, out _).Should().BeTrue(status);
        }

        responses.GetProperty("200").GetProperty("content").GetProperty("application/json")
            .GetProperty("schema").GetProperty("$ref").GetString()
            .Should().Be("#/components/schemas/AdvancementOptionsResponse");
        var schemas = json.RootElement.GetProperty("components").GetProperty("schemas");
        AssertRequired(schemas.GetProperty("AdvancementOptionsResponse"), "sourceRevision", "sourceContent",
            "capabilityId", "capabilityVersion", "entryId", "currentClassLevel", "targetClassLevel",
            "restoredClassLevels", "requiredNewGains");
        AssertRequired(schemas.GetProperty("AdvancementContentResponse"), "packId", "packVersion", "characterElementId");
        AssertRequired(schemas.GetProperty("RequiredNewGainResponse"), "classLevel", "methods");
        AssertRequired(schemas.GetProperty("FixedGainMethodResponse"), "method", "label", "rawInput");
        schemas.GetProperty("FixedGainMethod").GetProperty("enum").EnumerateArray()
            .Select(value => value.GetString()).Should().Equal("fixed");
        var build = schemas.GetProperty("CharacterBuildResponse").GetProperty("properties");
        build.TryGetProperty("advancement", out _).Should().BeFalse();
        build.TryGetProperty("partialResults", out _).Should().BeFalse();
        build.TryGetProperty("choiceAnnotations", out _).Should().BeFalse();
        json.RootElement.GetProperty("paths").GetProperty("/api/characters/{characterId}/build")
            .GetProperty("get").GetProperty("responses").GetProperty("200")
            .GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref")
            .GetString().Should().Be("#/components/schemas/CharacterBuildResponse");
        json.RootElement.GetProperty("paths").GetProperty("/api/characters/{characterId}/choices")
            .GetProperty("post").GetProperty("responses").GetProperty("200")
            .GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref")
            .GetString().Should().Be("#/components/schemas/CharacterBuildResponse");
    }

    [TestMethod]
    public async Task AdvancementOptions_OldPinAndInvalidSavedHistoryFailWithoutChangingState()
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: AddSuccessorAndReferenceFixture))
            .Build();
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1", PackVersion = "0.2.0",
            CharacterElementId = "srd521:character:default"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created);
        var oldId = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        var oldBefore = await ReadStored(oldId);
        var oldPath = OptionsPath(oldId, Guid.NewGuid().ToString(), 2, 0)
            .Replace("expectedPackId=srd-5.2.1-f05", "expectedPackId=srd-5.2.1")
            .Replace("expectedPackVersion=1.0.0", "expectedPackVersion=0.2.0");
        await AssertOptionsProblem(owner, oldPath, HttpStatusCode.Conflict, "character.capability-unavailable");
        (await ReadStored(oldId)).Should().Be(oldBefore);

        var id = await Create(owner);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var original = await ReadStored(id);
        var entry = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(original.Composition))
            .Advancement!.Entries.Single();
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(row => row.CharacterId == new CharacterId(id),
                testContext.CancellationToken);
            record.Composition = record.Composition.Replace("\"RawInput\":10", "\"RawInput\":11", StringComparison.Ordinal);
            record.Composition.Should().NotBe(original.Composition);
            await context.SaveChangesAsync(testContext.CancellationToken);
        }

        var invalid = await ReadStored(id);
        await AssertOptionsProblem(owner, OptionsPath(id, entry.EntryId, 2, 1),
            HttpStatusCode.Conflict, "character.saved-state-invalid");
        (await ReadStored(id)).Should().Be(invalid);

        var composition = (CharacterComposition)new Ruleset().DeserializePersistedComposition(original.Composition);
        var facts = BuildRules.Facts(composition);
        var choices = facts.Choices.Where(pair => pair.Key != _selection)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var conflicting = new BuildFacts(choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, facts.Advancement);
        await using (var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken))
        {
            var record = await context.Set<CharacterBuildRecord>().SingleAsync(row => row.CharacterId == new CharacterId(id),
                testContext.CancellationToken);
            record.Composition = JsonSerializer.Serialize(new CharacterComposition(composition.Build, conflicting));
            await context.SaveChangesAsync(testContext.CancellationToken);
        }

        var inconsistent = await ReadStored(id);
        await AssertOptionsProblem(owner, OptionsPath(id, entry.EntryId, 2, 0),
            HttpStatusCode.Conflict, "character.saved-state-invalid");
        (await ReadStored(id)).Should().Be(inconsistent);
    }

    [TestMethod]
    public async Task AdvancementOptions_TestRulesetHasNoDndCapability()
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, testRuleset: true))
            .Build();
        using var owner = await SignIn("owner");
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "TEST", Name = "Synthetic"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created,
            await create.Content.ReadAsStringAsync(testContext.CancellationToken));
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        var before = await ReadStored(id);
        var path = OptionsPath(id, Guid.NewGuid().ToString(), 2, 0)
            .Replace("expectedPackId=srd-5.2.1-f05", "expectedPackId=test-initialization")
            .Replace("expectedPackVersion=1.0.0", "expectedPackVersion=0.1.0")
            .Replace("expectedCharacterElementId=srd521%3Acharacter%3Adefault",
                "expectedCharacterElementId=test%3Acharacter%3Adefault");
        await AssertOptionsProblem(owner, path, HttpStatusCode.Conflict, "character.capability-unavailable");
        (await ReadStored(id)).Should().Be(before);
    }

    [TestMethod]
    [DataRow("1.0.0")]
    [DataRow("1.3.0")]
    public async Task AdvancementOptions_ReadEditRaceReturnsTheOriginalSnapshotRevision(string version)
    {
        await _host.DisposeAsync();
        var gate = new SnapshotGate();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: services =>
        {
            services.RemoveAll<ICharacterEditStore>();
            services.AddScoped<ICharacterEditStore>(provider =>
                new SnapshotGatedStore(ActivatorUtilities.CreateInstance<CharacterEditStore>(provider), gate));
        }))
            .Build();
        using var owner = await SignIn("owner");
        var id = await CreateForPin(owner, version);
        await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var before = await ReadStored(id);
        var entry = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(before.Composition))
            .Advancement!.Entries.Single();
        gate.Arm();
        var path = OptionsPath(id, entry.EntryId, 2, 1).Replace("expectedPackVersion=1.0.0",
            $"expectedPackVersion={version}", StringComparison.Ordinal);
        var pending = owner.GetAsync(path, testContext.CancellationToken);
        await gate.Captured.Task.WaitAsync(TimeSpan.FromSeconds(20), testContext.CancellationToken);
        var edited = await Action(owner, id, "name", new NameCharacterRequest(1, Guid.NewGuid(), "Revised"));
        edited.Revision.Should().Be(2);
        gate.Release.TrySetResult();
        using var response = await pending;
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        json.RootElement.GetProperty("sourceRevision").GetInt64().Should().Be(1);
        json.RootElement.GetProperty("entryId").GetString().Should().Be(entry.EntryId);
        (await ReadStored(id)).Revision.Should().Be(2);
        await AssertOptionsProblem(owner, path,
            HttpStatusCode.Conflict, "character.stale-revision");
    }

    private static void AssertRequired(JsonElement schema, params string[] names)
    {
        schema.GetProperty("required").EnumerateArray().Select(value => value.GetString()).Should().BeEquivalentTo(names);
    }

    private static string OptionsPath(Guid id, string entryId, int target, long revision)
    {
        return $"/api/characters/{id}/advancement/options?entryId={entryId}&targetClassLevel={target}&expectedRevision={revision}"
        + "&expectedPackId=srd-5.2.1-f05&expectedPackVersion=1.0.0&expectedCharacterElementId=srd521%3Acharacter%3Adefault";
    }

    private async Task AssertOptionsProblem(HttpClient client, string path, HttpStatusCode status, string code)
    {
        using var response = await client.GetAsync(path, testContext.CancellationToken);
        response.StatusCode.Should().Be(status, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        json.RootElement.GetProperty("code").GetString().Should().Be(code);
    }

    private AcceptanceGate? _gate;

    private sealed class PolicyValidationGuard
    {
        private int _remaining;

        public void FailSecondValidation()
        {
            Interlocked.Exchange(ref _remaining, 2);
        }

        public void Check()
        {
            if (Volatile.Read(ref _remaining) > 0 && Interlocked.Decrement(ref _remaining) == 0)
            {
                throw new CharacterContentUnavailableException();
            }
        }
    }

    private sealed class GuardedPolicyResolver(ICharacterBuildPolicyResolver inner, PolicyValidationGuard guard)
        : ICharacterBuildPolicyResolver
    {
        public bool Supports(CharacterContentBinding content)
        {
            return inner.Supports(content);
        }

        public ICharacterBuildRules Required(string rulesetId, CharacterContentBinding content)
        {
            return inner.Required(rulesetId, content);
        }

        public ICharacterBuildRules ValidatePinnedState(string rulesetId, CharacterContentBinding content,
            ICharacterComposition composition)
        {
            guard.Check();
            return inner.ValidatePinnedState(rulesetId, content, composition);
        }
    }

    private sealed class ReadCounter
    {
        private int _reads;
        public int Reads => Volatile.Read(ref _reads);
        public void Increment()
        {
            Interlocked.Increment(ref _reads);
        }
    }

    private sealed class CountingStore(
        ICharacterEditStore inner,
        ReadCounter counter,
        Func<EditAcceptanceCandidate, EditAcceptanceCandidate>? transformAcceptance = null) : ICharacterEditStore
    {
        public Task<CharacterEditState?> ReadAsync(Guid characterId, Guid ownerId, CancellationToken cancellationToken)
        {
            counter.Increment();
            return inner.ReadAsync(characterId, ownerId, cancellationToken);
        }

        public Task<CharacterOperationResult?> FindOperationAsync(Guid characterId, Guid ownerId, Guid operationId, CancellationToken cancellationToken)
        {
            return inner.FindOperationAsync(characterId, ownerId, operationId, cancellationToken);
        }

        public Task<bool> AcceptAsync(Character character, CharacterEditOperationRequest operation,
            CancellationToken cancellationToken, string? capabilityPayload = null)
        {
            return inner.AcceptAsync(character, operation, cancellationToken, capabilityPayload);
        }

        public Task<CharacterOperationResult> PreparePreviewAsync(Guid characterId, Guid ownerId, CharacterEditOperationRequest operation,
            Func<CancellationToken, Task<string>> generatePayload, CancellationToken cancellationToken)
        {
            return inner.PreparePreviewAsync(characterId, ownerId, operation, generatePayload, cancellationToken);
        }

        public Task<CharacterOperationResult> ConfirmPreviewAsync(Character character, Guid ownerId,
            CharacterEditOperationRequest operation, Func<Character, string, EditAcceptanceCandidate, CancellationToken, Task<Character>> applyPreparedOperation,
            CancellationToken cancellationToken)
        {
            return inner.ConfirmPreviewAsync(character, ownerId, operation,
                (current, payload, acceptance, token) => applyPreparedOperation(
                    current, payload, transformAcceptance?.Invoke(acceptance) ?? acceptance, token),
                cancellationToken);
        }

        public Task<CharacterOperationResult> CancelPreviewAsync(Guid characterId, Guid ownerId,
            CharacterEditOperationRequest operation, CancellationToken cancellationToken)
        {
            return inner.CancelPreviewAsync(characterId, ownerId, operation, cancellationToken);
        }

        public Task CompleteAsync(Guid characterId, long revision, Guid operationId, string? sheet, string? failure, CancellationToken cancellationToken)
        {
            return inner.CompleteAsync(characterId, revision, operationId, sheet, failure, cancellationToken);
        }

        public Task FailInterruptedAsync(CancellationToken cancellationToken)
        {
            return inner.FailInterruptedAsync(cancellationToken);
        }
    }

    private sealed class SnapshotGate
    {
        private int _armed;
        public TaskCompletionSource Captured { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Arm()
        {
            Interlocked.Exchange(ref _armed, 1);
        }

        public bool Take()
        {
            return Interlocked.Exchange(ref _armed, 0) == 1;
        }
    }

    private sealed class SnapshotGatedStore(ICharacterEditStore inner, SnapshotGate gate) : ICharacterEditStore
    {
        public async Task<CharacterEditState?> ReadAsync(Guid characterId, Guid ownerId, CancellationToken cancellationToken)
        {
            var state = await inner.ReadAsync(characterId, ownerId, cancellationToken);
            if (gate.Take())
            {
                gate.Captured.TrySetResult();
                await gate.Release.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
            }

            return state;
        }

        public Task<CharacterOperationResult?> FindOperationAsync(Guid characterId, Guid ownerId, Guid operationId, CancellationToken cancellationToken)
        {
            return inner.FindOperationAsync(characterId, ownerId, operationId, cancellationToken);
        }

        public Task<bool> AcceptAsync(Character character, CharacterEditOperationRequest operation,
            CancellationToken cancellationToken, string? capabilityPayload = null)
        {
            return inner.AcceptAsync(character, operation, cancellationToken, capabilityPayload);
        }

        public Task<CharacterOperationResult> PreparePreviewAsync(Guid characterId, Guid ownerId, CharacterEditOperationRequest operation,
            Func<CancellationToken, Task<string>> generatePayload, CancellationToken cancellationToken)
        {
            return inner.PreparePreviewAsync(characterId, ownerId, operation, generatePayload, cancellationToken);
        }

        public Task<CharacterOperationResult> ConfirmPreviewAsync(Character character, Guid ownerId,
            CharacterEditOperationRequest operation, Func<Character, string, EditAcceptanceCandidate, CancellationToken, Task<Character>> applyPreparedOperation,
            CancellationToken cancellationToken)
        {
            return inner.ConfirmPreviewAsync(character, ownerId, operation, applyPreparedOperation, cancellationToken);
        }

        public Task<CharacterOperationResult> CancelPreviewAsync(Guid characterId, Guid ownerId,
            CharacterEditOperationRequest operation, CancellationToken cancellationToken)
        {
            return inner.CancelPreviewAsync(characterId, ownerId, operation, cancellationToken);
        }

        public Task CompleteAsync(Guid characterId, long revision, Guid operationId, string? sheet, string? failure, CancellationToken cancellationToken)
        {
            return inner.CompleteAsync(characterId, revision, operationId, sheet, failure, cancellationToken);
        }

        public Task FailInterruptedAsync(CancellationToken cancellationToken)
        {
            return inner.FailInterruptedAsync(cancellationToken);
        }
    }

    private async Task UseGatedStore(bool fail = false)
    {
        await _host.DisposeAsync();
        _gate = new AcceptanceGate(fail);
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: services =>
        {
            services.RemoveAll<ICharacterEditStore>();
            services.AddScoped<ICharacterEditStore>(provider =>
                new GatedStore(ActivatorUtilities.CreateInstance<CharacterEditStore>(provider), _gate));
        }))
            .Build();
    }

    private sealed class AcceptanceGate(bool fail)
    {
        private int _arrivals;
        public TaskCompletionSource BothCandidates { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public System.Collections.Concurrent.ConcurrentBag<string> CandidateEntries { get; } = [];

        public async Task WaitAsync(Character character, CancellationToken cancellationToken)
        {
            if (fail)
            {
                throw new InvalidOperationException("Injected failure before acceptance.");
            }

            CandidateEntries.Add(BuildRules.Facts(character.Build!.Composition).Advancement!.Entries.Single().EntryId);
            if (Interlocked.Increment(ref _arrivals) == 2)
            {
                BothCandidates.TrySetResult();
            }

            await Release.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
        }
    }

    private sealed class GatedStore(ICharacterEditStore inner, AcceptanceGate gate) : ICharacterEditStore
    {
        public Task<CharacterEditState?> ReadAsync(Guid characterId, Guid ownerId, CancellationToken cancellationToken)
        {
            return inner.ReadAsync(characterId, ownerId, cancellationToken);
        }

        public Task<CharacterOperationResult?> FindOperationAsync(Guid characterId, Guid ownerId, Guid operationId, CancellationToken cancellationToken)
        {
            return inner.FindOperationAsync(characterId, ownerId, operationId, cancellationToken);
        }

        public async Task<bool> AcceptAsync(Character character, CharacterEditOperationRequest operation,
            CancellationToken cancellationToken, string? capabilityPayload = null)
        {
            await gate.WaitAsync(character, cancellationToken);
            return await inner.AcceptAsync(character, operation, cancellationToken, capabilityPayload);
        }

        public Task<CharacterOperationResult> PreparePreviewAsync(Guid characterId, Guid ownerId, CharacterEditOperationRequest operation,
            Func<CancellationToken, Task<string>> generatePayload, CancellationToken cancellationToken)
        {
            return inner.PreparePreviewAsync(characterId, ownerId, operation, generatePayload, cancellationToken);
        }

        public Task<CharacterOperationResult> ConfirmPreviewAsync(Character character, Guid ownerId,
            CharacterEditOperationRequest operation, Func<Character, string, EditAcceptanceCandidate, CancellationToken, Task<Character>> applyPreparedOperation,
            CancellationToken cancellationToken)
        {
            return inner.ConfirmPreviewAsync(character, ownerId, operation, applyPreparedOperation, cancellationToken);
        }

        public Task<CharacterOperationResult> CancelPreviewAsync(Guid characterId, Guid ownerId,
            CharacterEditOperationRequest operation, CancellationToken cancellationToken)
        {
            return inner.CancelPreviewAsync(characterId, ownerId, operation, cancellationToken);
        }

        public Task CompleteAsync(Guid characterId, long revision, Guid operationId, string? sheet, string? failure, CancellationToken cancellationToken)
        {
            return inner.CompleteAsync(characterId, revision, operationId, sheet, failure, cancellationToken);
        }

        public Task FailInterruptedAsync(CancellationToken cancellationToken)
        {
            return inner.FailInterruptedAsync(cancellationToken);
        }
    }

    private static void AddOriginalFixture(IServiceCollection services)
    {
        services.RemoveAll<CharacterContentCatalog>();
        services.AddSingleton(provider =>
        {
            var catalog = new CharacterContentCatalog(provider.GetRequiredService<ContentPackReader>(),
                provider.GetRequiredService<RulesetContentRegistry>(), provider.GetRequiredService<CharacterRulesets>(),
                provider.GetServices<CharacterContentRegistration>(), provider);
            catalog.AddEmbeddedPack(typeof(Ruleset).Assembly, F05CharacterAdvancementContent.ResourceName);
            return catalog;
        });
    }

    private static void AddSuccessorFixture(IServiceCollection services)
    {
        services.RemoveAll<CharacterContentCatalog>();
        services.AddSingleton(provider =>
        {
            var catalog = new CharacterContentCatalog(provider.GetRequiredService<ContentPackReader>(),
                provider.GetRequiredService<RulesetContentRegistry>(), provider.GetRequiredService<CharacterRulesets>(),
                provider.GetServices<CharacterContentRegistration>(), provider);
            var assembly = typeof(Ruleset).Assembly;
            catalog.AddEmbeddedPack(assembly, F05CharacterAdvancementContent.ResourceName);
            catalog.AddEmbeddedPack(assembly, F05CharacterAdvancementContent.SuccessorResourceName);
            return catalog;
        });
    }

    internal static void AddWeaponFixture(IServiceCollection services)
    {
        services.RemoveAll<CharacterContentCatalog>();
        services.AddSingleton(provider =>
        {
            var catalog = new CharacterContentCatalog(provider.GetRequiredService<ContentPackReader>(),
                provider.GetRequiredService<RulesetContentRegistry>(), provider.GetRequiredService<CharacterRulesets>(),
                provider.GetServices<CharacterContentRegistration>(), provider);
            var assembly = typeof(Ruleset).Assembly;
            catalog.AddEmbeddedPack(assembly, F05CharacterAdvancementContent.ResourceName);
            catalog.AddEmbeddedPack(assembly, F05CharacterAdvancementContent.SuccessorResourceName);
            catalog.AddEmbeddedPack(assembly, F05CharacterAdvancementContent.WeaponResourceName);
            return catalog;
        });
    }

    private static void AddSuccessorAndReferenceFixture(IServiceCollection services)
    {
        services.RemoveAll<CharacterContentCatalog>();
        services.AddSingleton(provider =>
        {
            var catalog = new CharacterContentCatalog(provider.GetRequiredService<ContentPackReader>(),
                provider.GetRequiredService<RulesetContentRegistry>(), provider.GetRequiredService<CharacterRulesets>(),
                provider.GetServices<CharacterContentRegistration>(), provider);
            var assembly = typeof(Ruleset).Assembly;
            catalog.AddEmbeddedPack(assembly, "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json");
            catalog.AddEmbeddedPack(assembly, F05CharacterAdvancementContent.ResourceName);
            catalog.AddEmbeddedPack(assembly, F05CharacterAdvancementContent.SuccessorResourceName);
            return catalog;
        });
    }

    private async Task<HttpClient> SignIn(string username)
    {
        var browser = _host.CreateBrowserClient();
        using var response = await Write(browser, "/api/identity/sign-in",
            new SignInRequest { Username = username, Password = _password });
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        return browser;
    }

    private async Task<Guid> CreateForPin(HttpClient browser, string version)
    {
        if (version == "1.0.0")
        {
            return await Create(browser);
        }

        version.Should().Be("1.3.0");
        using var create = await Write(browser, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = version,
            CharacterElementId = "srd521:character:default", Name = "Fighter"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync(testContext.CancellationToken));
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        using var read = await browser.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        read.StatusCode.Should().Be(HttpStatusCode.OK, await read.Content.ReadAsStringAsync(testContext.CancellationToken));
        var build = (await read.Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken))!;
        build.Content.PackId.Should().Be("srd-5.2.1-f05");
        build.Content.PackVersion.Should().Be(version);
        return id;
    }

    private async Task<Guid> Create(HttpClient browser)
    {
        // Create through an actual predecessor catalog; the current host then reopens
        // the saved 1.0 binding without rewriting its pin or composition.
        await using var predecessor = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: AddOriginalFixture))
            .Build();
        using var predecessorBrowser = predecessor.CreateBrowserClient();
        using (var signIn = await Write(predecessorBrowser, "/api/identity/sign-in",
                   new SignInRequest { Username = "owner", Password = _password }))
        {
            signIn.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        var catalog = predecessor.Services.GetRequiredService<CharacterContentCatalog>();
        catalog.Options.Should().ContainSingle(option => option.Content.PackId == "srd-5.2.1-f05"
            && option.Content.PackVersion == "1.0.0");
        using var create = await Write(predecessorBrowser, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = "1.0.0",
            CharacterElementId = "srd521:character:default", Name = "Fighter"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync(testContext.CancellationToken));
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
        using var reopened = await browser.GetAsync($"/api/characters/{id}/build", testContext.CancellationToken);
        reopened.StatusCode.Should().Be(HttpStatusCode.OK, await reopened.Content.ReadAsStringAsync(testContext.CancellationToken));
        var build = (await reopened.Content.ReadFromJsonAsync<CharacterBuildResponse>(testContext.CancellationToken))!;
        build.Content.PackId.Should().Be("srd-5.2.1-f05");
        build.Content.PackVersion.Should().Be("1.0.0");
        return id;
    }

    private async Task<Guid> CreateSuccessor(HttpClient browser)
    {
        using var response = await Write(browser, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5", PackId = "srd-5.2.1-f05", PackVersion = "1.1.0",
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
        await using var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken);
        var characterId = new CharacterId(id);
        var record = await context.Set<CharacterBuildRecord>().SingleAsync(row => row.CharacterId == characterId,
            testContext.CancellationToken);
        var count = await context.Set<CharacterEditOperationRecord>().CountAsync(row => row.CharacterId == characterId,
            testContext.CancellationToken);
        return new(record.Composition, record.Revision, count, record.Sheet);
    }

    private async Task<Receipt[]> ReadReceipts(Guid id)
    {
        await using var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken);
        var characterId = new CharacterId(id);
        var rows = await context.Set<CharacterEditOperationRecord>().AsNoTracking()
            .Where(row => row.CharacterId == characterId).OrderBy(row => row.Revision)
            .ToArrayAsync(testContext.CancellationToken);
        return rows.Select(row => new Receipt(row.CharacterId, row.OperationId, row.Revision!.Value, row.Fingerprint,
            row.Status!, row.Failure, row.Sheet)).ToArray();
    }

    private async Task AssertAcceptedReceipt(Guid id, ICharacterEditRequest request, Receipt[] before, Stored stored, bool failed = false)
    {
        var receipts = await ReadReceipts(id);
        receipts.Should().HaveCount(before.Length + 1);
        receipts.Where(receipt => receipt.OperationId != request.OperationId).Should().BeEquivalentTo(before);
        var receipt = receipts.Should().ContainSingle(item => item.OperationId == request.OperationId).Subject;
        receipt.CharacterId.Should().Be(new CharacterId(id));
        receipt.Revision.Should().Be(request.ExpectedRevision + 1);
        stored.Revision.Should().Be(receipt.Revision);
        receipt.Fingerprint.Should().Be(RequestFingerprint(
            id, request, await ReadContentBinding(id)));
        receipt.Status.Should().Be(failed ? "failed" : "ready");
        receipt.Failure.Should().Be(failed ? "Calculation failed. Submit an edit to recalculate." : null);
        receipt.Sheet.Should().Be(stored.Sheet);
        if (failed)
        {
            receipt.Sheet.Should().BeNull();
        }
    }

    private static string RequestFingerprint(
        Guid characterId,
        ICharacterEditRequest request,
        CharacterContentBinding content)
    {
        var operationKind = request is ICharacterCapabilityEditRequest
            ? $"character-capability-edit:{request.GetType().Name}"
            : $"character-build-edit:{request.GetType().Name}";
        return CharacterOperationFingerprint.Create(
            characterId, operationKind, content, request.ExpectedRevision, request);
    }

    private async Task<CharacterContentBinding> ReadContentBinding(Guid id)
    {
        await using var context = await _host.Services.GetRequiredService<IDbContextFactory<CharactersContext>>()
            .CreateDbContextAsync(testContext.CancellationToken);
        var record = await context.Set<CharacterBuildRecord>().SingleAsync(
            row => row.CharacterId == new CharacterId(id), testContext.CancellationToken);
        return new(record.PackId, record.PackVersion, record.CharacterElementId);
    }

    private sealed record Receipt(CharacterId CharacterId, Guid OperationId, long Revision, string Fingerprint,
        string Status, string? Failure, string? Sheet);

    private sealed record Stored(string Composition, long Revision, int ReceiptCount, string? Sheet);
}

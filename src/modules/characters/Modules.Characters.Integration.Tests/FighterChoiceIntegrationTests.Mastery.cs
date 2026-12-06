using System.Net;
using System.Reflection;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Modules.Characters.Integration.Tests;
using Starlights.Application.Content;
using Starlights.Integration;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Integration.Tests;

public sealed partial class FighterChoiceIntegrationTests
{
    private static bool MatchesMasterySelection(string selectionId, string suffix)
    {
        return selectionId.EndsWith(suffix, StringComparison.Ordinal)
        || (suffix == "/masteries" && FighterChoiceIdentity.TryReadSelection(selectionId, out var origin)
            && origin?.DecisionId == "masteries");
    }

    private static readonly string[] _masteryAnswers =
    [
        "srd521:mastery:greatsword", "srd521:mastery:flail", "srd521:mastery:spear",
        "srd521:mastery:javelin", "srd521:mastery:greatclub", "srd521:mastery:shortbow"
    ];

    [TestMethod]
    [DataRow("1.1.0")]
    [DataRow("1.2.0")]
    [DataRow("1.3.0")]
    public async Task MasteryCanonicalChoicePersistsOneOrderedClassAnswerAndReopens(string version)
    {
        await UseMasteryHost(version);
        using var owner = await SignIn("owner");
        var id = await CreateMasteryCharacter(owner, version);
        var state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var stored = await ReadStored(id);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(stored.Composition));
        var entry = facts.Advancement!.Entries.Single();
        string[] path = [entry.GrantOccurrence, entry.ClassElementId];
        var selectionId = FighterChoiceIdentity.Selection(Guid.Parse(entry.EntryId), path, "masteries");
        var mastery = state.Selections.Single(item => item.Id == selectionId);
        mastery.OriginId.Should().Be($"{_selection}/{_fighter}");
        mastery.Count.Should().Be(3);
        mastery.Options.Should().Contain(item => item.Id == _masteryAnswers[0] && item.Eligibility.State == "eligible");
        var rules = MasteryRules(version);
        var declared = rules.Element(_fighter).Rules.Single(rule => rule.Id == "masteries");
        using var packStream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            $"Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-{version}.json")!;
        using var pack = await JsonDocument.ParseAsync(packStream, cancellationToken: testContext.CancellationToken);
        mastery.Options.Select(item => item.Id).Should().BeEquivalentTo(pack.RootElement.GetProperty("elements")
            .EnumerateArray().Where(item => item.GetProperty("type").GetString() == "mastery")
            .Select(item => item.GetProperty("id").GetString()));
        mastery.Options.Should().OnlyContain(item => item.Eligibility.State == "eligible");
        // declared.Count.Should().Be(mastery.Count);
        var answers = new[] { _masteryAnswers[3], _masteryAnswers[1], _masteryAnswers[0] };
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), selectionId, answers));
        stored = await ReadStored(id);
        facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(stored.Composition));
        facts.Choices.Keys.Should().NotContain(key => key.EndsWith("/masteries", StringComparison.Ordinal) || key == selectionId);
        var savedChoice = facts.Advancement!.ClassChoices.Should().ContainSingle().Subject;
        savedChoice.EntryId.Should().Be(entry.EntryId);
        savedChoice.GrantPath.Should().Equal(path);
        savedChoice.DecisionId.Should().Be("masteries");
        savedChoice.Answers.Should().Equal(answers);
        var envelope = await ReadMasteryEnvelope(owner, id);
        AssertMasteryAnnotations(envelope, selectionId, entry, answers, "active");
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        var after = await ReadMasteryEnvelope(reopened, id);
        after.Build.Selections.Single(item => item.Id == selectionId).RecordedAnswers.Select(item => item.AnswerId).Should().Equal(answers);
        AssertMasteryAnnotations(after, selectionId, entry, answers, "active");
        (await ReadStored(id)).Should().Be(stored);
    }

    [TestMethod]
    public async Task MasteryRealPinnedCapacityLowerRestoreRetainsAllAnswersWithoutAnOrderingWinner()
    {
        await UseMasteryHost();
        using var owner = await SignIn("owner");
        var id = await CreateMasteryCharacter(owner, "1.3.0");
        var state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var entry = BuildRules.Facts(new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition))
            .Advancement!.Entries.Single();
        var selectionId = FighterChoiceIdentity.Selection(Guid.Parse(entry.EntryId), [entry.GrantOccurrence, _fighter], "masteries");
        var pin = new CharacterContentBinding("srd-5.2.1-f05", "1.3.0", "srd521:character:default");
        foreach (var (level, count) in new[] { (1, 3), (4, 4), (10, 5), (16, 6) })
        {
            if (level != 1)
            {
                var previous = (await ReadMasteryEnvelope(owner, id)).Advancement.Entries.Single().ClassLevel;
                using var edit = await Write(owner, $"/api/characters/{id}/advancement",
                    new FighterAdvancementEditRequest(state.Revision, pin, Guid.NewGuid(), Guid.Parse(entry.EntryId), level,
                        Enumerable.Range(previous + 1, level - previous).Select(value => new FighterFixedGainRequest(value, FixedGainMethod.Fixed)).ToArray()));
                edit.StatusCode.Should().Be(HttpStatusCode.OK, await edit.Content.ReadAsStringAsync(testContext.CancellationToken));
                state = (await edit.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!.Build;
            }

            state.Selections.Single(item => item.Id == selectionId).Count.Should().Be(count);
            state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), selectionId, _masteryAnswers.Take(count).ToArray()));
            if (level == 4)
            {
                var advancement = FighterChoiceIdentity.Selection(Guid.Parse(entry.EntryId), [_fighter, "class-level:4"], "advancement");
                state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(),
                    advancement, ["srd521:general-feat:ability-score-improvement"]));
            }
        }

        using (var lower = await Write(owner, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(state.Revision, pin, Guid.NewGuid(), Guid.Parse(entry.EntryId), 1, [])))
        {
            lower.StatusCode.Should().Be(HttpStatusCode.OK, await lower.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var lowered = await ReadMasteryEnvelope(owner, id);
        var selection = lowered.Build.Selections.Single(item => item.Id == selectionId);
        selection.Count.Should().Be(3);
        selection.ExcessCount.Should().Be(3);
        selection.RecordedAnswers.Select(item => item.AnswerId).Should().Equal(_masteryAnswers);
        selection.RecordedAnswers.Should().OnlyContain(item => item.State == "invalid" && item.Reasons.Count > 0);
        var identities = lowered.ChoiceAnnotations.RetainedAnswers.Where(item => item.DecisionId == selectionId)
            .Select(item => item.AnswerOccurrenceId).ToArray();
        var stored = await ReadStored(id);
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        AssertMasteryAnnotations(await ReadMasteryEnvelope(reopened, id), selectionId, entry, _masteryAnswers, "invalid");
        (await ReadStored(id)).Should().Be(stored);
        using (var restore = await Write(reopened, $"/api/characters/{id}/advancement",
                   new FighterAdvancementEditRequest(lowered.Build.Revision, pin, Guid.NewGuid(), Guid.Parse(entry.EntryId), 16, [])))
        {
            restore.StatusCode.Should().Be(HttpStatusCode.OK, await restore.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var restored = await ReadMasteryEnvelope(reopened, id);
        AssertMasteryAnnotations(restored, selectionId, entry, _masteryAnswers, "active");
        restored.ChoiceAnnotations.RetainedAnswers.Where(item => item.DecisionId == selectionId)
            .Select(item => item.AnswerOccurrenceId).Should().Equal(identities);
    }

    [TestMethod]
    [DataRow("1.2.0")]
    [DataRow("1.3.0")]
    public async Task MasteryGreatswordGrazeUsesExactPinnedAnswerAndSurvivesReopen(string version)
    {
        await UseMasteryHost(version);
        using var owner = await SignIn("owner");
        var id = await CreateMasteryCharacter(owner, version);
        var state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var entry = BuildRules.Facts(new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition))
            .Advancement!.Entries.Single();
        var selectionId = FighterChoiceIdentity.Selection(Guid.Parse(entry.EntryId), [entry.GrantOccurrence, _fighter], "masteries");
        state = await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(state.Revision, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        state = await Action(owner, id, "ability-scores", new AssignCharacterAbilitiesRequest(state.Revision, Guid.NewGuid(),
            new()
            {
                ["strength"] = 16,
                ["dexterity"] = 14,
                ["constitution"] = 14,
                ["intelligence"] = 10,
                ["wisdom"] = 10,
                ["charisma"] = 10
            }));
        foreach (var (suffix, answer) in new[] { ("/species", "srd521:species:human"), ("/size", "srd521:size:medium") })
        {
            var selection = state.Selections.Single(item => item.Id.EndsWith(suffix, StringComparison.Ordinal));
            state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), selection.Id, [answer]));
        }

        var equipment = state.Selections.Single(item => item.Id == $"{_selection}/{_fighter}/equipment");
        var package = equipment.Options.Single(item => item.Id.EndsWith(":a", StringComparison.Ordinal));
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), equipment.Id, [package.Id]));
        state = await Action(owner, id, "equipment-claims", new ClaimCharacterEquipmentRequest(state.Revision, Guid.NewGuid(), equipment.Id));
        var sword = BuildRules.Facts(new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition))
            .Receipts.SelectMany(receipt => receipt.Items).Single(item => item.ElementId == "srd521:item:greatsword");
        var pin = new CharacterContentBinding("srd-5.2.1-f05", version, "srd521:character:default");
        using (var wield = await Write(owner, $"/api/characters/{id}/advancement/wield",
                   new FighterWieldEditRequest(state.Revision, pin, Guid.NewGuid(), sword.Id, ["left", "right"])))
        {
            wield.StatusCode.Should().Be(HttpStatusCode.OK, await wield.Content.ReadAsStringAsync(testContext.CancellationToken));
        }

        var absent = await ReadMasteryEnvelope(owner, id);
        absent.PartialResults.WeaponAttacks.Should().ContainSingle();
        absent.PartialResults.WeaponAttacks![0].Mastery.Should().BeEquivalentTo(
            new DndWeaponMasteryResult(DndWeaponMasteryState.Absent, null, [], []));
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(absent.Build.Revision, Guid.NewGuid(), selectionId, _masteryAnswers.Take(3).ToArray()));
        var envelope = await ReadMasteryEnvelope(owner, id);
        var attack = envelope.PartialResults.WeaponAttacks!.Single();
        attack.OwnedItemId.Should().Be(sword.Id);
        attack.ElementId.Should().Be(sword.ElementId);
        attack.ToHit.Should().Be(5);
        attack.Damage.Should().Be("2d6+3 slashing");
        attack.Mastery.State.Should().Be(DndWeaponMasteryState.Resolved);
        attack.Mastery.Effect.Should().Be(DndWeaponMasteryKind.Graze);
        var source = attack.Mastery.Sources.Should().ContainSingle().Subject;
        source.SelectionId.Should().Be(selectionId);
        source.AnswerId.Should().Be(_masteryAnswers[0]);
        source.AnswerOccurrenceId.Should().Be(envelope.ChoiceAnnotations.RetainedAnswers
            .Single(item => item.DecisionId == selectionId && item.AnswerId == source.AnswerId).AnswerOccurrenceId);
        MasteryRules(version).Element(source.AnswerId).Property<Starlights.RuleSets.DND5E5.Content.WeaponMasteryProperty>()!
            .WeaponId.Should().Be(sword.ElementId);
        var stored = await ReadStored(id);
        var composition = new Ruleset().DeserializePersistedComposition(stored.Composition);
        DndF05BuildResponse WithMastery(DndWeaponMasteryResult mastery)
        {
            return envelope with
            {
                PartialResults = envelope.PartialResults with
                {
                    WeaponAttacks = [attack with { Mastery = mastery }]
                }
            };
        }

        ValidateEnvelope(WithMastery(attack.Mastery with { Effect = null }), valid: false);
        ValidateEnvelope(WithMastery(attack.Mastery with { Sources = [source, source] }), valid: false);
        ValidateEnvelope(WithMastery(attack.Mastery with { Sources = [source with { AnswerOccurrenceId = "forged" }] }), valid: false);
        ValidateEnvelopeSources(WithMastery(attack.Mastery with
        {
            Effect = DndWeaponMasteryKind.Sap
        }),
            MasteryRules(version), composition, valid: false);
        var wireOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var wire = JsonSerializer.SerializeToNode(attack, wireOptions)!;
        wire.AsObject().Remove("mastery");
        Action missingMastery = () => wire.Deserialize<DndWeaponAttack>(wireOptions);
        missingMastery.Should().Throw<JsonException>();
        Action invalidEnum = () => JsonSerializer.Deserialize<DndWeaponMasteryResult>(
            """{"state":"resolved","effect":"invented","sources":[],"issues":[]}""", wireOptions);
        invalidEnum.Should().Throw<JsonException>();
        AssertMasteryProjectionFailsClosed(MasteryRules(version), composition, sword.ElementId);
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
        using var reopened = await SignIn("owner");
        var after = await ReadMasteryEnvelope(reopened, id);
        after.PartialResults.WeaponAttacks!.Single().Should().BeEquivalentTo(attack);
        (await ReadStored(id)).Should().Be(stored);
    }

    [TestMethod]
    public async Task MasteryReadyOnePointTwoGenericFallbackUsesValidatedTypedResult()
    {
        await UseMasteryHost("1.2.0");
        using var owner = await SignIn("owner");
        var id = await CreateMasteryCharacter(owner, "1.2.0");
        var state = (await owner.GetFromJsonAsync<CharacterBuildResponse>(
            $"/api/characters/{id}/build", testContext.CancellationToken))!;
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
        state = await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(state.Revision, Guid.NewGuid(), "physical-dice", ConfirmReplacement: true));
        state = await Action(owner, id, "ability-scores", new AssignCharacterAbilitiesRequest(
            state.Revision, Guid.NewGuid(),
            new()
            {
                ["strength"] = 16,
                ["dexterity"] = 14,
                ["constitution"] = 14,
                ["intelligence"] = 10,
                ["wisdom"] = 10,
                ["charisma"] = 10
            }));
        await Choose("/ability-increases", "srd521:soldier-increases:str-con");
        await Choose("/skills", "srd521:skill:insight", "srd521:skill:survival");
        await Choose("/skillful", "srd521:skill:perception");
        await Choose("/gaming-set", "srd521:gaming-set:dice");
        await Choose("/versatile", "srd521:origin-feat:alert");
        await Choose("/fighting-style", "srd521:fighting-style:defense");
        await Choose("/masteries", _masteryAnswers[0], _masteryAnswers[1], _masteryAnswers[2]);
        await Choose("/languages", "srd521:language:dwarvish", "srd521:language:elvish");
        foreach (var selection in state.Selections.Where(item => item.Id.EndsWith("/equipment", StringComparison.Ordinal)).ToArray())
        {
            var option = selection.Options.Single(item => item.Id.EndsWith(":a", StringComparison.Ordinal));
            state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
                state.Revision, Guid.NewGuid(), selection.Id, [option.Id]));
            state = await Action(owner, id, "equipment-claims",
                new ClaimCharacterEquipmentRequest(state.Revision, Guid.NewGuid(), selection.Id));
        }

        var composition = new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition);
        var facts = BuildRules.Facts(composition);
        var entry = facts.Advancement!.Entries.Single();
        var selectionId = FighterChoiceIdentity.Selection(Guid.Parse(entry.EntryId),
            [entry.GrantOccurrence, entry.ClassElementId], "masteries");
        var greatsword = facts.Receipts.SelectMany(receipt => receipt.Items)
            .Single(item => item.ElementId == "srd521:item:greatsword");
        var pin = new CharacterContentBinding("srd-5.2.1-f05", "1.2.0", "srd521:character:default");
        using (var wield = await Write(owner, $"/api/characters/{id}/advancement/wield",
                   new FighterWieldEditRequest(state.Revision, pin, Guid.NewGuid(), greatsword.Id, ["left", "right"])))
        {
            wield.StatusCode.Should().Be(HttpStatusCode.OK, await wield.Content.ReadAsStringAsync(testContext.CancellationToken));
            state = (await wield.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!.Build;
        }

        var envelope = await ReadMasteryEnvelope(owner, id);
        envelope.Build.Content.PackVersion.Should().Be("1.2.0");
        envelope.Build.SheetReady.Should().BeTrue();
        envelope.Build.Sheet!.Attacks.Should().ContainSingle().Which.Mastery.Should().Be("Graze");
        var typedAttack = envelope.PartialResults.WeaponAttacks!.Should().ContainSingle().Subject;
        typedAttack.Mastery.State.Should().Be(DndWeaponMasteryState.Resolved);
        typedAttack.Mastery.Effect.Should().Be(DndWeaponMasteryKind.Graze);
        var source = typedAttack.Mastery.Sources.Should().ContainSingle().Subject;
        source.SelectionId.Should().Be(selectionId);
        source.AnswerId.Should().Be(_masteryAnswers[0]);
        source.AnswerOccurrenceId.Should().Be(envelope.ChoiceAnnotations.RetainedAnswers
            .Single(answer => answer.DecisionId == selectionId && answer.AnswerId == source.AnswerId).AnswerOccurrenceId);

        var stored = await ReadStored(id);
        composition = new Ruleset().DeserializePersistedComposition(stored.Composition);
        AssertGenericMasteryProjectionFailsClosed(MasteryRules("1.2.0"), composition);
    }

    [TestMethod]
    public async Task MasteryMalformedWrongEntryWrongPathAndDuplicateAnswersFailWithoutPersistence()
    {
        await UseMasteryHost();
        using var owner = await SignIn("owner");
        var id = await CreateMasteryCharacter(owner, "1.3.0");
        var state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(0, Guid.NewGuid(), _selection, [_fighter]));
        var stored = await ReadStored(id);
        var composition = (CharacterComposition)new Ruleset().DeserializePersistedComposition(stored.Composition);
        var facts = BuildRules.Facts(composition);
        var entry = facts.Advancement!.Entries.Single();
        string[] path = [entry.GrantOccurrence, _fighter];
        var selectionId = FighterChoiceIdentity.Selection(Guid.Parse(entry.EntryId), path, "masteries");
        var badSelections = new[]
        {
            $"{_selection}/{_fighter}/masteries", selectionId + "=", "dnd5e5-s1.invalid",
            FighterChoiceIdentity.Selection(Guid.NewGuid(), path, "masteries"),
            FighterChoiceIdentity.Selection(Guid.Parse(entry.EntryId), [_fighter, entry.GrantOccurrence], "masteries"),
            FighterChoiceIdentity.Selection(Guid.Parse(entry.EntryId), path, "Masteries")
        };
        foreach (var invalid in badSelections)
        {
            using var response = await Write(owner, $"/api/characters/{id}/choices",
                new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), invalid, [_masteryAnswers[0]]));
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadStored(id)).Should().Be(stored);
        }

        foreach (var answers in new[]
        {
            new[] { _masteryAnswers[0], _masteryAnswers[0] }, new[] { "other-pin:mastery:greatsword" },
            new[] { _fighter }, _masteryAnswers.Take(4).ToArray()
        })
        {
            using var response = await Write(owner, $"/api/characters/{id}/choices",
                new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), selectionId, answers));
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await ReadStored(id)).Should().Be(stored);
        }

        var validator = _host.Services.GetRequiredService<IPersistedCompositionContentValidatorResolver>()
            .ResolveRequired(F05CharacterAdvancementContent.FighterSuccessorKey, typeof(CharacterComposition));
        var choice = new FighterAdvancementFacts.ClassChoice(entry.EntryId, path, "masteries", [_masteryAnswers[0]]);
        foreach (var invalidChoices in new FighterAdvancementFacts.ClassChoice[][]
        {
            [choice, choice], [choice with { Answers = [_masteryAnswers[0], _masteryAnswers[0]] }],
            [choice with { EntryId = Guid.NewGuid().ToString("D") }],
            [choice with { GrantPath = [_fighter, entry.GrantOccurrence] }],
            [choice with { Answers = ["other-pin:mastery:greatsword"] }]
        })
        {
            var invalid = MasteryComposition(composition, classChoices: invalidChoices);
            Action validate = () => validator.ValidatePersistedComposition(invalid);
            validate.Should().Throw<InvalidSavedBuildCompositionException>();
        }

        foreach (var duplicateAuthority in new[] { $"{_selection}/{_fighter}/masteries", selectionId })
        {
            var generic = facts.Choices.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            generic[duplicateAuthority] = [_masteryAnswers[0]];
            var invalid = new CharacterComposition(composition.Build, new BuildFacts(generic, facts.Inputs, facts.Receipts,
                facts.ArmorId, facts.WeaponId, facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds,
                new FighterAdvancementFacts(facts.Advancement.Version, facts.Advancement.Entries, [choice],
                    facts.Advancement.HitPointGains, facts.Advancement.AbilityIncreases), facts.WieldIntents));
            Action validate = () => MasteryRules("1.3.0").Validate(invalid);
            validate.Should().Throw<InvalidSavedBuildCompositionException>();
        }

        FighterChoiceIdentity.Answer(Guid.Parse(entry.EntryId), path, "masteries", _masteryAnswers[0])
            .Should().NotBe(FighterChoiceIdentity.Answer(Guid.NewGuid(), path, "masteries", _masteryAnswers[0]))
            .And.NotBe(FighterChoiceIdentity.Answer(Guid.Parse(entry.EntryId), [_fighter, entry.GrantOccurrence], "masteries", _masteryAnswers[0]));
    }

    [TestMethod]
    public async Task MasteryWeaponFieldsStayAbsentOnOldPinAndNullForPendingOrFailed()
    {
        await UseMasteryHost("1.1.0");
        using (var owner = await SignIn("owner"))
        {
            var oldId = await CreateMasteryCharacter(owner, "1.1.0");
            using var read = await owner.GetAsync($"/api/characters/{oldId}/advancement/build", testContext.CancellationToken);
            read.StatusCode.Should().Be(HttpStatusCode.OK);
            using var oldJson = JsonDocument.Parse(await read.Content.ReadAsStringAsync(testContext.CancellationToken));
            oldJson.RootElement.GetProperty("partialResults").TryGetProperty("weaponAttacks", out _).Should().BeFalse();
        }

        await UseMasteryHost();
        using var currentOwner = await SignIn("owner");
        var id = await CreateMasteryCharacter(currentOwner, "1.3.0");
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

            var envelope = await ReadMasteryEnvelope(currentOwner, id);
            envelope.PartialResults.WeaponAttacks.Should().BeNull();
            envelope.PartialResults.HandIntents.Should().BeNull();
            envelope.PartialResults.WieldOffers.Should().BeNull();
            envelope.Build.Sheet.Should().BeNull();
        }
    }

    private static CharacterComposition MasteryComposition(CharacterComposition original,
        IReadOnlyList<FighterAdvancementFacts.ClassChoice>? classChoices = null, bool dormant = false)
    {
        var facts = BuildRules.Facts(original);
        var advancement = facts.Advancement!;
        return new(original.Build, new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds,
            new FighterAdvancementFacts(advancement.Version, advancement.Entries.Select(entry => dormant ? entry with { Active = false } : entry).ToArray(),
                classChoices ?? advancement.ClassChoices, advancement.HitPointGains, advancement.AbilityIncreases), facts.WieldIntents));
    }

    private static void AssertMasteryProjectionFailsClosed(BuildRules rules, ICharacterComposition composition, string weaponId)
    {
        var original = (CharacterComposition)composition;
        var facts = BuildRules.Facts(original);
        var view = rules.View(original);
        var method = typeof(DndF05BuildResponse).Assembly.GetType(
            "Starlights.RuleSets.DND5E5.Endpoints.Advancement.DndWeaponMasteryProjection", throwOnError: true)!
            .GetMethod("Project", BindingFlags.Static | BindingFlags.NonPublic)!;
        var profile = rules.Element(weaponId).Property<Starlights.RuleSets.DND5E5.Content.WeaponProfileProperty>()!;
        DndWeaponMasteryResult Project(BuildFacts input, BuildView inputView,
            Starlights.RuleSets.DND5E5.Content.WeaponProfileProperty? pinned = null)
        {
            return (DndWeaponMasteryResult)method.Invoke(null, [rules, input, inputView, weaponId, pinned ?? profile])!;
        }

        foreach (var answerState in new[] { AnswerState.Invalid, AnswerState.Dormant })
        {
            var invalidView = view with
            {
                RetainedAnswers = view.RetainedAnswers.Select(answer =>
                answer.AnswerId == _masteryAnswers[0] ? answer with
                {
                    State = answerState
                } : answer).ToArray()
            };
            Project(facts, invalidView).State.Should().Be(DndWeaponMasteryState.Unavailable);
        }

        Project(facts, view with
        {
            RetainedAnswers = [.. view.RetainedAnswers, view.RetainedAnswers.Single(answer => answer.AnswerId == _masteryAnswers[0])]
        })
            .State.Should().Be(DndWeaponMasteryState.Unavailable);
        Project(facts, view with
        {
            RetainedAnswers = view.RetainedAnswers.Where(answer => answer.AnswerId != _masteryAnswers[0]).ToArray()
        })
            .State.Should().Be(DndWeaponMasteryState.Unavailable);
        Project(facts, view, profile with { Mastery = "Sap" }).State.Should().Be(DndWeaponMasteryState.Unavailable);
        var root = facts.Advancement!.ClassChoices.Single();
        // Synthetic retained-over-capacity snapshots isolate result projection. The
        // authenticated capacity test above exercises the real pinned lower/restore path.
        foreach (var answers in new[] { _masteryAnswers.Take(4).ToArray(), _masteryAnswers.Take(4).Reverse().ToArray() })
        {
            var excess = MasteryComposition(original, classChoices: [root with { Answers = answers }]);
            var excessView = rules.View(excess);
            excessView.RetainedAnswers.Where(answer => answer.DecisionId == view.RetainedAnswers
                    .Single(item => item.AnswerId == _masteryAnswers[0]).DecisionId)
                .Should().HaveCount(4).And.OnlyContain(answer => answer.State == AnswerState.Invalid && answer.Reasons.Count > 0);
            Project(BuildRules.Facts(excess), excessView).State.Should().Be(DndWeaponMasteryState.Unavailable);
        }
        // Synthetic dormant entry: the current authenticated class-removal journey is
        // unsupported, and the root grant cannot become dormant merely by lowering to 1.
        var dormant = MasteryComposition(original, dormant: true);
        var dormantView = rules.View(dormant);
        dormantView.Selections.Should().NotContain(selection => selection.Id.EndsWith("/masteries", StringComparison.Ordinal));
        dormantView.RetainedAnswers.Where(answer => answer.AnswerId == _masteryAnswers[0])
            .Should().ContainSingle().Which.State.Should().Be(AnswerState.Dormant);
        Project(BuildRules.Facts(dormant), dormantView).State.Should().Be(DndWeaponMasteryState.Unavailable);
    }

    private static void AssertGenericMasteryProjectionFailsClosed(BuildRules rules, ICharacterComposition composition)
    {
        var view = rules.View(composition) with
        {
            Attacks = [new Attack("Greatsword", 5, "2d6+3 slashing", "Graze")]
        };
        var projector = typeof(DndF05BuildResponse).Assembly.GetType(
            "Starlights.RuleSets.DND5E5.Endpoints.Building.DndCharacterBuildSnapshotProjector", throwOnError: true)!
            .GetMethod("GenericAttacks", BindingFlags.Static | BindingFlags.NonPublic)!;
        var facts = BuildRules.Facts(composition);
        IReadOnlyList<CharacterAttackResponse> Project(BuildView input)
        {
            return (IReadOnlyList<CharacterAttackResponse>)projector.Invoke(null, [rules, composition, input, facts])!;
        }

        foreach (var answerState in new[] { AnswerState.Invalid, AnswerState.Dormant })
        {
            var invalid = view with
            {
                RetainedAnswers = view.RetainedAnswers.Select(answer =>
                answer.AnswerId == _masteryAnswers[0] ? answer with
                {
                    State = answerState
                } : answer).ToArray()
            };
            Project(invalid).Should().ContainSingle().Which.Mastery.Should().BeNull();
        }

        var ambiguous = view with
        {
            RetainedAnswers = [.. view.RetainedAnswers, view.RetainedAnswers.Single(answer => answer.AnswerId == _masteryAnswers[0])]
        };
        Project(ambiguous).Should().ContainSingle().Which.Mastery.Should().BeNull();
    }

    private async Task UseMasteryHost(string version = "1.3.0")
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .ConfigureServices(testServices => CharacterTestContent.ConfigureServices(testServices, configure: version switch
            {
                "1.1.0" => AddSuccessorFixture,
                "1.2.0" => AddWeaponFixture,
                _ => null
            }))
            .Build();
    }

    private async Task<Guid> CreateMasteryCharacter(HttpClient owner, string version)
    {
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5",
            PackId = "srd-5.2.1-f05",
            PackVersion = version,
            CharacterElementId = "srd521:character:default",
            Name = "Mastery identity"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created, await create.Content.ReadAsStringAsync(testContext.CancellationToken));
        return (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(testContext.CancellationToken))!.Id;
    }

    private BuildRules MasteryRules(string version)
    {
        return (BuildRules)_host.Services.GetRequiredService<ICharacterBuildPolicyResolver>()
        .Required("DND5E5", new CharacterContentBinding("srd-5.2.1-f05", version, "srd521:character:default"));
    }

    private async Task<DndF05BuildResponse> ReadMasteryEnvelope(HttpClient owner, Guid id)
    {
        using var response = await owner.GetAsync($"/api/characters/{id}/advancement/build", testContext.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        var result = (await response.Content.ReadFromJsonAsync<DndF05BuildResponse>(testContext.CancellationToken))!;
        ValidateEnvelope(result, valid: true);
        var composition = new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition);
        ValidateEnvelopeSources(result, MasteryRules(result.Build.Content.PackVersion), composition, valid: true);
        return result;
    }

    private static void AssertMasteryAnnotations(DndF05BuildResponse envelope, string selectionId,
        FighterAdvancementFacts.ClassEntry entry, string[] answers, string state)
    {
        envelope.Build.RetainedAnswers.Where(item => item.DecisionId == selectionId).Select(item => item.AnswerId).Should().Equal(answers);
        envelope.Build.RetainedAnswers.Where(item => item.DecisionId == selectionId).Should().OnlyContain(item => item.State == state);
        var annotation = envelope.ChoiceAnnotations.Selections.Single(item => item.SelectionId == selectionId);
        annotation.OriginKind.Should().Be(DndChoiceAnnotations.OriginKind.Class);
        annotation.ClassOrigin!.EntryId.Should().Be(Guid.Parse(entry.EntryId));
        annotation.ClassOrigin.GrantPath.Should().Equal(entry.GrantOccurrence, _fighter);
        annotation.ClassOrigin.DecisionId.Should().Be("masteries");
        foreach (var answer in answers)
        {
            var retained = envelope.ChoiceAnnotations.RetainedAnswers.Single(item => item.DecisionId == selectionId && item.AnswerId == answer);
            retained.OriginKind.Should().Be(DndChoiceAnnotations.OriginKind.Class);
            retained.AnswerOccurrenceId.Should().Be(FighterChoiceIdentity.Answer(Guid.Parse(entry.EntryId),
                [entry.GrantOccurrence, _fighter], "masteries", answer));
        }
    }
}

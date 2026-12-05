using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Integration;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Integration.Tests;

public sealed partial class FighterChoiceIntegrationTests
{
    [TestMethod]
    public async Task PreF05Catalog_EnumeratesEveryBindingAndValidatesOnlyTheProduction020Fighter()
    {
        await UseReferenceHost();
        var catalog = _host.Services.GetRequiredService<CharacterContentCatalog>();
        var resolver = _host.Services.GetRequiredService<ICharacterBuildPolicyResolver>();
        var ruleset = (Ruleset)_host.Services.GetRequiredService<CharacterRulesets>().GetRequired("DND5E5");
        var interpreter = _host.Services.GetServices<IRulesetContentInterpreter<ContentPack>>()
            .Should().ContainSingle().Which;
        var bindings = catalog.AvailableOptions
            .Where(option => option.RulesetId == "DND5E5" && option.Content.PackId == "srd-5.2.1")
            .Select(option => option.Content)
            .OrderBy(binding => binding.PackVersion, StringComparer.Ordinal)
            .ToArray();

        // arrange - enumerate exact catalog bindings, including versions not selected for new Characters
        bindings.Should().Equal(
            new CharacterContentBinding("srd-5.2.1", "0.1.0", "srd521:character:default"),
            new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default"));

        // act - validate each exact binding through production content interpretation and initialization
        var results = bindings.Select(binding =>
        {
            var composition = ruleset.Initialize(binding);
            ruleset.Validate(binding, composition);
            var pack = interpreter.Interpret(catalog.GetContentPackDocument(binding));
            var root = pack.Elements[binding.CharacterElementId];

            if (binding.PackVersion == "0.1.0")
            {
                ((CharacterComposition)composition).Facts.Should().BeNull();
                root.Rules.Should().BeEmpty();
                resolver.Supports(binding).Should().BeFalse();
                return (binding.PackVersion, HasValidFighter: false);
            }

            var buildRules = (BuildRules)resolver.Required("DND5E5", binding);
            var initialized = buildRules.Initialize(binding);
            ruleset.Validate(binding, initialized);
            var selection = buildRules.View(initialized).Selections
                .Single(item => item.Id == "srd521:character:default/class");
            selection.CandidateResults.Single(candidate => candidate.Element.Id == _fighter)
                .Eligibility.State.Should().Be(EligibilityState.Eligible);
            var withFighter = buildRules.RecordChoice(initialized, selection.Id, [_fighter]);
            buildRules.Validate(withFighter);
            ruleset.Validate(binding, withFighter);
            BuildRules.Facts(withFighter).Choices[selection.Id].Should().Equal(_fighter);
            return (binding.PackVersion, HasValidFighter: true);
        }).ToArray();

        // assert
        results.Should().Equal(("0.1.0", false), ("0.2.0", true));
    }

    [TestMethod]
    public async Task Legacy020ToF05130_RepresentativeSourceFactsAndAnswerIdentitiesValidateAtTarget()
    {
        async Task<Guid> CreateCharacter(HttpClient owner, string packId, string version)
        {
            using var response = await Write(owner, "/api/characters", new CreateCharacterRequest
            {
                RulesetId = "DND5E5",
                PackId = packId,
                PackVersion = version,
                CharacterElementId = "srd521:character:default",
                Name = "G04 source-to-target boundary"
            });
            response.StatusCode.Should().Be(HttpStatusCode.Created,
                await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            return (await response.Content.ReadFromJsonAsync<CreateCharacterResponse>(
                testContext.CancellationToken))!.Id;
        }

        async Task<(CharacterBuildResponse State, string Composition, string EmptyMasteryComposition,
            string MasterySelectionId)> RecordRepresentativeJourney(HttpClient owner, Guid id, bool target)
        {
            var state = await ReadG04Build(owner, id);

            async Task Choose(string suffix, params string[] answers)
            {
                var selection = state.Selections.Single(item =>
                    item.Id.EndsWith(suffix, StringComparison.Ordinal));
                state = await Action(owner, id, "choices",
                    new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), selection.Id, answers));
            }

            // arrange - one production-valid answer from each of the 14 legacy Choice families
            await Choose("/class", _fighter);
            await Choose("/species", "srd521:species:human");
            await Choose("/background", "srd521:background:soldier");
            await Choose("/size", "srd521:size:medium");
            state = await Action(owner, id, "ability-scores",
                new AssignCharacterAbilitiesRequest(state.Revision, Guid.NewGuid(), new Dictionary<string, int>
                {
                    ["strength"] = 15, ["dexterity"] = 14, ["constitution"] = 13,
                    ["intelligence"] = 8, ["wisdom"] = 10, ["charisma"] = 12
                }));
            await Choose("/ability-increases", "srd521:soldier-increases:str-con");
            await Choose("/skills", "srd521:skill:insight", "srd521:skill:survival");
            await Choose("/skillful", "srd521:skill:perception");
            await Choose("/gaming-set", "srd521:gaming-set:dice");
            await Choose("/versatile", "srd521:origin-feat:alert");
            await Choose("/fighting-style", "srd521:fighting-style:defense");

            string masterySelectionId;
            if (target)
            {
                var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
                    (await ReadStored(id)).Composition));
                var entry = facts.Advancement!.Entries.Single();
                masterySelectionId = FighterChoiceIdentity.Selection(Guid.Parse(entry.EntryId),
                    [entry.GrantOccurrence, entry.ClassElementId], "masteries");
            }
            else
            {
                masterySelectionId = state.Selections.Single(item =>
                    item.Id.EndsWith("/masteries", StringComparison.Ordinal)).Id;
            }
            state = await Action(owner, id, "choices",
                new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), masterySelectionId, []));
            var emptyMasteryComposition = (await ReadStored(id)).Composition;

            var masteryAnswers = new[]
            {
                "srd521:mastery:greatsword", "srd521:mastery:flail", "srd521:mastery:javelin"
            };
            state = await Action(owner, id, "choices",
                new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), masterySelectionId, masteryAnswers));
            await Choose("/languages", "srd521:language:dwarvish", "srd521:language:elvish");

            var packages = state.Selections.Where(item =>
                item.Id.EndsWith("/equipment", StringComparison.Ordinal)).ToArray();
            foreach (var package in packages)
            {
                state = await Action(owner, id, "choices",
                    new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), package.Id,
                        [package.Options.Single(option => option.Id.EndsWith(":a", StringComparison.Ordinal)).Id]));
            }

            foreach (var package in packages)
            {
                state = await Action(owner, id, "equipment-claims",
                    new ClaimCharacterEquipmentRequest(state.Revision, Guid.NewGuid(), package.Id));
            }

            return (state, (await ReadStored(id)).Composition, emptyMasteryComposition, masterySelectionId);
        }

        // arrange - create and persist an ordinary source-pin Fighter through production HTTP workflows
        await UseReferenceHost();
        using var sourceOwner = await SignIn("owner");
        var sourceId = await CreateCharacter(sourceOwner, "srd-5.2.1", "0.2.0");
        var sourceJourney = await RecordRepresentativeJourney(sourceOwner, sourceId, target: false);
        var sourceComposition = new Ruleset().DeserializePersistedComposition(sourceJourney.Composition);
        var sourceFacts = BuildRules.Facts(sourceComposition);
        var sourcePin = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var sourceRules = (BuildRules)_host.Services.GetRequiredService<ICharacterBuildPolicyResolver>()
            .Required("DND5E5", sourcePin);
        sourceRules.Validate(sourceComposition);
        var sourceMasteryKey = sourceJourney.MasterySelectionId;
        sourceFacts.Choices.Keys.Should().HaveCount(14);
        sourceFacts.Choices.Keys.Should().Contain(sourceMasteryKey);
        sourceFacts.Advancement.Should().BeNull();
        sourceFacts.WieldIntents.Should().BeNull();
        var sourceJsonFacts = JsonNode.Parse(sourceJourney.Composition)!["Facts"]!.AsObject();
        sourceJsonFacts.Select(property => property.Key).Should().BeEquivalentTo(
        [
            "Choices", "Inputs", "Receipts", "ArmorId", "WeaponId",
            "AbilityGeneration", "OptionOverrides", "SourceIds"
        ]);
        var sourceEmptyFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            sourceJourney.EmptyMasteryComposition));
        sourceEmptyFacts.Choices.Should().ContainKey(sourceMasteryKey);
        sourceEmptyFacts.Choices[sourceMasteryKey].Should().BeEmpty();

        // act - exercise optional-field decoding, source-default identity and explicit-empty Source semantics
        var absentExtensions = JsonNode.Parse(sourceJourney.Composition)!.AsObject();
        var absentFacts = absentExtensions["Facts"]!.AsObject();
        absentFacts.Remove("AbilityGeneration");
        absentFacts.Remove("OptionOverrides");
        absentFacts.Remove("SourceIds");
        var decodedLegacyShape = new Ruleset().DeserializePersistedComposition(absentExtensions.ToJsonString());
        sourceRules.Validate(decodedLegacyShape);
        var decodedFacts = BuildRules.Facts(decodedLegacyShape);
        decodedFacts.AbilityGeneration.Method.Should().Be("standard-array");
        decodedFacts.OptionOverrides.Should().BeEmpty();
        decodedFacts.SourceIds.Should().BeNull();
        sourceRules.View(decodedLegacyShape).Sources.Should().ContainSingle(source =>
            source.Id == "source:srd-5.2.1" && source.Selected);

        var explicitNullSources = JsonNode.Parse(sourceJourney.Composition)!.AsObject();
        explicitNullSources["Facts"]!["SourceIds"] = null;
        var decodedNullSources = new Ruleset().DeserializePersistedComposition(explicitNullSources.ToJsonString());
        sourceRules.Validate(decodedNullSources);
        BuildRules.Facts(decodedNullSources).SourceIds.Should().BeNull();
        sourceRules.View(decodedNullSources).Sources.Should().ContainSingle(source =>
            source.Id == "source:srd-5.2.1" && source.Selected);

        var emptySources = JsonNode.Parse(sourceJourney.Composition)!.AsObject();
        emptySources["Facts"]!["SourceIds"] = new JsonArray();
        var decodedEmptySources = new Ruleset().DeserializePersistedComposition(emptySources.ToJsonString());
        sourceRules.Validate(decodedEmptySources);
        sourceRules.View(decodedEmptySources).Sources.Should().ContainSingle(source =>
            source.Id == "source:srd-5.2.1" && !source.Selected);
        var explicitNullWield = JsonNode.Parse(sourceJourney.Composition)!.AsObject();
        explicitNullWield["Facts"]!["WieldIntents"] = null;
        Action invalidNullWield = () => new Ruleset().DeserializePersistedComposition(
            explicitNullWield.ToJsonString());
        invalidNullWield.Should().Throw<JsonException>();
        var explicitNullAdvancement = JsonNode.Parse(sourceJourney.Composition)!.AsObject();
        explicitNullAdvancement["Facts"]!["Advancement"] = null;
        Action invalidNullAdvancement = () => new Ruleset().DeserializePersistedComposition(
            explicitNullAdvancement.ToJsonString());
        invalidNullAdvancement.Should().Throw<JsonException>();
        var inventedOverride = JsonNode.Parse(sourceJourney.Composition)!.AsObject();
        inventedOverride["Facts"]!["OptionOverrides"] = new JsonObject { ["not-a-root-offer"] = true };
        var decodedOverride = new Ruleset().DeserializePersistedComposition(inventedOverride.ToJsonString());
        Action invalidOverride = () => sourceRules.Validate(decodedOverride);
        invalidOverride.Should().Throw<InvalidSavedBuildCompositionException>();

        var catalog = _host.Services.GetRequiredService<CharacterContentCatalog>();
        var interpreter = _host.Services.GetRequiredService<IRulesetContentInterpreter<ContentPack>>();
        var sourceContent = interpreter.Interpret(catalog.GetContentPackDocument(sourcePin));
        sourceContent.Elements[sourcePin.CharacterElementId].CharacterOptions.Should().BeEmpty();

        // act - repeat the same answer-family and receipt journey under the exact 1.3.0 target binding
        await UseMasteryHost("1.3.0");
        using var targetOwner = await SignIn("owner");
        var targetId = await CreateCharacter(targetOwner, "srd-5.2.1-f05", "1.3.0");
        var targetJourney = await RecordRepresentativeJourney(targetOwner, targetId, target: true);
        var targetComposition = new Ruleset().DeserializePersistedComposition(targetJourney.Composition);
        var targetFacts = BuildRules.Facts(targetComposition);
        var targetPin = new CharacterContentBinding("srd-5.2.1-f05", "1.3.0", "srd521:character:default");
        var targetRules = MasteryRules("1.3.0");

        // assert - target revalidation preserves each selected non-mastery identity and both receipts
        targetRules.Validate(targetComposition);
        new Ruleset().Validate(targetPin, targetComposition);
        targetFacts.Choices.Keys.Should().HaveCount(13);
        targetFacts.Choices.Should().NotContainKey(sourceMasteryKey);
        targetFacts.Advancement!.Entries.Should().ContainSingle(entry =>
            entry.ClassElementId == _fighter && entry.GrantOccurrence == "srd521:character:default/class"
            && entry.ClassLevel == 1 && entry.Active);
        var targetEntry = targetFacts.Advancement.Entries.Single();
        FighterChoiceIdentity.Selection(Guid.Parse(targetEntry.EntryId),
            [targetEntry.GrantOccurrence, targetEntry.ClassElementId], "masteries")
            .Should().Be(targetJourney.MasterySelectionId);
        targetFacts.Advancement.ClassChoices.Should().ContainSingle(choice =>
            choice.EntryId == targetEntry.EntryId
                && choice.DecisionId == "masteries"
                && choice.GrantPath.SequenceEqual(new[] { "srd521:character:default/class", _fighter },
                    StringComparer.Ordinal)
                && choice.Answers.SequenceEqual(sourceFacts.Choices[sourceMasteryKey], StringComparer.Ordinal));
        targetFacts.Choices.Should().BeEquivalentTo(sourceFacts.Choices
            .Where(pair => pair.Key != sourceMasteryKey)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));
        targetFacts.Receipts.Should().BeEquivalentTo(sourceFacts.Receipts, options => options.WithStrictOrdering());
        targetFacts.Inputs.Should().BeEquivalentTo(sourceFacts.Inputs);
        targetFacts.SourceIds.Should().Equal(sourceFacts.SourceIds!);
        sourceRules.View(sourceComposition).Abilities.Select(ability => ability.Score)
            .Should().Equal(17, 14, 14, 8, 10, 12);
        targetRules.View(targetComposition).Abilities.Select(ability => ability.Score)
            .Should().Equal(17, 14, 14, 8, 10, 12);

        var targetItems = targetFacts.Receipts.SelectMany(receipt => receipt.Items).ToArray();
        var retainedArmorId = targetItems.Single(item => item.ElementId == "srd521:item:chain-mail").Id;
        var retainedWeaponId = targetItems.Single(item => item.ElementId == "srd521:item:greatsword").Id;
        var noInferredWieldFacts = new BuildFacts(targetFacts.Choices, targetFacts.Inputs, targetFacts.Receipts,
            retainedArmorId, retainedWeaponId, targetFacts.AbilityGeneration, targetFacts.OptionOverrides,
            targetFacts.SourceIds, targetFacts.Advancement, []);
        var noInferredWield = new CharacterComposition(new BuildPart("awaiting-choices"), noInferredWieldFacts);
        targetRules.Validate(noInferredWield);
        new Ruleset().Validate(targetPin, noInferredWield);
        targetRules.View(noInferredWield).Attacks.Should().BeEmpty();

        var targetEmptyFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            targetJourney.EmptyMasteryComposition));
        targetEmptyFacts.Advancement!.ClassChoices.Should().BeEmpty();
        targetFacts.AbilityGeneration.Method.Should().Be(sourceFacts.AbilityGeneration.Method);
        targetFacts.AbilityGeneration.Rolls.Should().BeEmpty();

        var targetContent = interpreter.Interpret(catalog.GetContentPackDocument(targetPin));
        foreach (var answer in sourceFacts.Choices.Values.SelectMany(answers => answers))
        {
            targetContent.Elements.Should().ContainKey(answer);
        }

        sourceContent.Elements["srd521:gaming-set:dice"].Type.Should().Be("gaming-set");
        targetContent.Elements["srd521:gaming-set:dice"].Type.Should().Be("tool");
        sourceContent.Elements["srd521:item:greatsword"].Property<WeaponProperty>().Should().NotBeNull();
        targetContent.Elements["srd521:item:greatsword"].Property<WeaponProfileProperty>().Should().NotBeNull();
        sourceContent.Elements["srd521:origin-feat:alert"].Property<FeatDefinitionProperty>().Should().BeNull();
        targetContent.Elements["srd521:origin-feat:alert"].Property<FeatDefinitionProperty>().Should().NotBeNull();
        sourceContent.Elements["srd521:fighting-style:defense"].Property<FeatDefinitionProperty>().Should().BeNull();
        targetContent.Elements["srd521:fighting-style:defense"].Property<FeatDefinitionProperty>().Should().NotBeNull();
    }

    [TestMethod]
    public async Task Target130CurrencyOnlyReceipts_ValidateTheSourcePackageAlternativesAndStableOrigins()
    {
        await UseMasteryHost("1.3.0");
        using var owner = await SignIn("owner");
        var id = await CreateMasteryCharacter(owner, "1.3.0");
        var state = await ReadG04Build(owner, id);

        // arrange - choose Fighter C and Soldier B, the two legacy currency-only receipt shapes
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), _selection, [_fighter]));
        var fighterPackage = state.Selections.Single(selection =>
            selection.Id == $"{_selection}/{_fighter}/equipment");
        fighterPackage.Options.Should().Contain(option => option.Id == "srd521:fighter-package:c");

        // act - retain each package as a target receipt using the production endpoints
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), fighterPackage.Id, ["srd521:fighter-package:c"]));
        state = await Action(owner, id, "equipment-claims", new ClaimCharacterEquipmentRequest(
            state.Revision, Guid.NewGuid(), fighterPackage.Id));
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), "srd521:character:default/background",
            ["srd521:background:soldier"]));
        var soldierPackage = state.Selections.Single(selection =>
            selection.Id == "srd521:character:default/background/srd521:background:soldier/equipment");
        soldierPackage.Options.Should().Contain(option => option.Id == "srd521:soldier-package:b");
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), soldierPackage.Id, ["srd521:soldier-package:b"]));
        state = await Action(owner, id, "equipment-claims", new ClaimCharacterEquipmentRequest(
            state.Revision, Guid.NewGuid(), soldierPackage.Id));

        // assert - the target validator accepts exact origin, amount and no-item identity
        var composition = new Ruleset().DeserializePersistedComposition((await ReadStored(id)).Composition);
        var facts = BuildRules.Facts(composition);
        MasteryRules("1.3.0").Validate(composition);
        new Ruleset().Validate(new CharacterContentBinding(
            "srd-5.2.1-f05", "1.3.0", "srd521:character:default"), composition);
        facts.Receipts.Should().BeEquivalentTo(
        [
            new EquipmentReceipt(fighterPackage.Id, "srd521:fighter-package:c", 155, []),
            new EquipmentReceipt(soldierPackage.Id, "srd521:soldier-package:b", 50, [])
        ], options => options.WithStrictOrdering());
    }

    [TestMethod]
    public async Task Legacy020FighterChoices_RetainEmptyPartialEditedAndDormantMasteries()
    {
        await UseReferenceHost();
        using var owner = await SignIn("owner");

        // arrange
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5",
            PackId = "srd-5.2.1",
            PackVersion = "0.2.0",
            CharacterElementId = "srd521:character:default",
            Name = "G04 source-state probe"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created,
            await create.Content.ReadAsStringAsync(testContext.CancellationToken));
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(
            testContext.CancellationToken))!.Id;
        var state = await ReadG04Build(owner, id);
        state.Content.Should().Be(new CharacterBuildContentResponse(
            "srd-5.2.1", "0.2.0", "srd521:character:default"));
        state.Selections.Single(selection => selection.Id == _selection)
            .RecordedAnswers.Should().BeEmpty();
        await CaptureG04CompositionAsync("source-020-initial", id);

        // act - select Fighter and explicitly save an empty mastery answer
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), _selection, [_fighter]));
        var mastery = state.Selections.Single(selection => selection.Id.EndsWith(
            "/masteries", StringComparison.Ordinal));
        mastery.Count.Should().Be(3);
        mastery.Options.Should().Contain(option => option.Id == _masteryAnswers[0]);
        mastery.Options.Should().Contain(option => option.Id == _masteryAnswers[1]);
        var masterySelectionId = mastery.Id;
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), masterySelectionId, []));

        // assert
        state.Selections.Single(selection => selection.Id == masterySelectionId)
            .RecordedAnswers.Should().BeEmpty();
        var emptyFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            (await ReadStored(id)).Composition));
        emptyFacts.Choices[masterySelectionId].Should().BeEmpty();
        await CaptureG04CompositionAsync("source-020-empty-mastery", id);

        // act - record a partial mastery choice, then edit its ordered answer set
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), masterySelectionId, [_masteryAnswers[0]]));
        state.BuildComplete.Should().BeFalse();
        state.Selections.Single(selection => selection.Id == masterySelectionId)
            .RecordedAnswers.Select(answer => answer.AnswerId).Should().Equal(_masteryAnswers[0]);
        await CaptureG04CompositionAsync("source-020-partial-mastery", id);

        var editedAnswers = new[] { _masteryAnswers[1], _masteryAnswers[0] };
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), masterySelectionId, editedAnswers));

        // assert
        state.Selections.Single(selection => selection.Id == masterySelectionId)
            .RecordedAnswers.Select(answer => answer.AnswerId).Should().Equal(editedAnswers);
        var editedFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            (await ReadStored(id)).Composition));
        editedFacts.Choices[masterySelectionId].Should().Equal(editedAnswers);
        await CaptureG04CompositionAsync("source-020-edited-mastery", id);

        // act - remove the only authorized Source, making the saved Fighter intent dormant
        state = await Action(owner, id, "sources", new SetCharacterSourcesRequest(
            state.Revision, Guid.NewGuid(), []));

        // assert
        state.Sources.Should().ContainSingle().Which.Selected.Should().BeFalse();
        state.RetainedAnswers.Where(answer => answer.DecisionId == masterySelectionId)
            .Select(answer => answer.AnswerId).Should().Equal(editedAnswers);
        state.RetainedAnswers.Where(answer => answer.DecisionId == masterySelectionId)
            .Should().OnlyContain(answer => answer.State == "dormant");
        var dormantFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            (await ReadStored(id)).Composition));
        dormantFacts.Choices[masterySelectionId].Should().Equal(editedAnswers);
        await CaptureG04CompositionAsync("source-020-dormant-mastery", id);

        // act - restore the exact declared Source
        state = await Action(owner, id, "sources", new SetCharacterSourcesRequest(
            state.Revision, Guid.NewGuid(), ["source:srd-5.2.1"]));

        // assert
        state.Sources.Should().ContainSingle().Which.Selected.Should().BeTrue();
        state.RetainedAnswers.Where(answer => answer.DecisionId == masterySelectionId)
            .Select(answer => answer.AnswerId).Should().Equal(editedAnswers);
        state.RetainedAnswers.Where(answer => answer.DecisionId == masterySelectionId)
            .Should().OnlyContain(answer => answer.State == "active");
        (await ReadG04Build(owner, id)).Content.PackVersion.Should().Be("0.2.0");

        // act - record the real source's currency-only Fighter and Soldier package variants
        var fighterEquipment = state.Selections.Single(selection =>
            selection.Id == $"{_selection}/{_fighter}/equipment");
        fighterEquipment.Options.Should().Contain(option => option.Id == "srd521:fighter-package:c");
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), fighterEquipment.Id, ["srd521:fighter-package:c"]));
        state = await Action(owner, id, "equipment-claims", new ClaimCharacterEquipmentRequest(
            state.Revision, Guid.NewGuid(), fighterEquipment.Id));
        var fighterReceipt = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            (await ReadStored(id)).Composition)).Receipts.Single(receipt =>
                receipt.SelectionId == fighterEquipment.Id);
        fighterReceipt.OptionId.Should().Be("srd521:fighter-package:c");
        fighterReceipt.Gold.Should().Be(155);
        fighterReceipt.Items.Should().BeEmpty();
        await CaptureG04CompositionAsync("source-020-fighter-currency-only-receipt", id);

        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), "srd521:character:default/background",
            ["srd521:background:soldier"]));
        var soldierEquipment = state.Selections.Single(selection =>
            selection.Id == "srd521:character:default/background/srd521:background:soldier/equipment");
        soldierEquipment.Options.Should().Contain(option => option.Id == "srd521:soldier-package:b");
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), soldierEquipment.Id, ["srd521:soldier-package:b"]));
        state = await Action(owner, id, "equipment-claims", new ClaimCharacterEquipmentRequest(
            state.Revision, Guid.NewGuid(), soldierEquipment.Id));

        // assert
        var receipts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            (await ReadStored(id)).Composition)).Receipts;
        receipts.Should().HaveCount(2);
        receipts.Single(receipt => receipt.SelectionId == soldierEquipment.Id).Should().BeEquivalentTo(
            new EquipmentReceipt(soldierEquipment.Id, "srd521:soldier-package:b", 50, []));
        await CaptureG04CompositionAsync("source-020-soldier-currency-only-receipt", id);
    }

    [TestMethod]
    public async Task Legacy020FighterWithMissingConstitution_PersistsAndReopensAfterPhysicalDiceSwitchWithoutInputs()
    {
        await UseReferenceHost();
        using var owner = await SignIn("owner");

        // arrange - reach an actual source-pin Fighter through the production choice writer
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5",
            PackId = "srd-5.2.1",
            PackVersion = "0.2.0",
            CharacterElementId = "srd521:character:default",
            Name = "G04 missing Constitution"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created,
            await create.Content.ReadAsStringAsync(testContext.CancellationToken));
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(
            testContext.CancellationToken))!.Id;
        var state = await ReadG04Build(owner, id);
        state.Content.Should().Be(new CharacterBuildContentResponse(
            "srd-5.2.1", "0.2.0", "srd521:character:default"));

        // act - select Fighter, then replace the default array with a legitimate partial assignment
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), _selection, [_fighter]));
        var partialInputs = new Dictionary<string, int>
        {
            ["strength"] = 15,
            ["dexterity"] = 14,
            ["intelligence"] = 8,
            ["wisdom"] = 10,
            ["charisma"] = 12
        };
        state = await Action(owner, id, "ability-scores",
            new AssignCharacterAbilitiesRequest(state.Revision, Guid.NewGuid(), partialInputs));

        // assert - the current application accepts and persists the source Fighter without Constitution
        state.BuildComplete.Should().BeFalse();
        state.Selections.Single(selection => selection.Id == _selection)
            .RecordedAnswers.Select(answer => answer.AnswerId).Should().Equal(_fighter);
        var partialConstitution = state.Abilities.Single(ability => ability.Id == "constitution");
        partialConstitution.Input.Should().BeNull();
        partialConstitution.Score.Should().Be(0);
        partialConstitution.IsFallback.Should().BeTrue();
        partialConstitution.Issue.Should().Contain("Required ability assignment is missing");
        var partialStored = await ReadStored(id);
        var partialComposition = new Ruleset().DeserializePersistedComposition(partialStored.Composition);
        var partialFacts = BuildRules.Facts(partialComposition);
        partialFacts.Inputs.Should().BeEquivalentTo(partialInputs);
        partialFacts.Inputs.Should().NotContainKey("constitution");
        partialFacts.Choices[_selection].Should().Equal(_fighter);
        testContext.WriteLine($"G04 source 0.2.0 partial-assignment persisted Composition body: {partialStored.Composition}");
        await ReadAndCaptureG04Build(owner, id, "source-020-fighter-missing-constitution");

        // act - switch to physical dice without submitting any ability inputs
        state = await Action(owner, id, "ability-generation",
            new ChangeCharacterAbilityGenerationRequest(state.Revision, Guid.NewGuid(), "physical-dice",
                ConfirmReplacement: true));

        // assert - the method and empty Inputs are durable; no roll or score was fabricated
        state.AbilityGeneration.Method.Should().Be("physical-dice");
        state.AbilityGeneration.Rolls.Should().BeEmpty();
        state.Abilities.Should().OnlyContain(ability => ability.Input == null);
        var physicalConstitution = state.Abilities.Single(ability => ability.Id == "constitution");
        physicalConstitution.Score.Should().Be(0);
        physicalConstitution.IsFallback.Should().BeTrue();
        physicalConstitution.Issue.Should().Contain("Required ability assignment is missing");
        var physicalStored = await ReadStored(id);
        var physicalFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(physicalStored.Composition));
        physicalFacts.Inputs.Should().BeEmpty();
        physicalFacts.AbilityGeneration.Method.Should().Be("physical-dice");
        physicalFacts.AbilityGeneration.Rolls.Should().BeEmpty();
        physicalFacts.Choices[_selection].Should().Equal(_fighter);
        testContext.WriteLine($"G04 source 0.2.0 physical-dice/no-input persisted Composition body: {physicalStored.Composition}");
        await ReadAndCaptureG04Build(owner, id, "source-020-physical-dice-without-inputs");

        // act - restart the shared integration host against its same isolated SQLite storage
        await UseReferenceHost();
        using var reopened = await SignIn("owner");
        var restored = await ReadAndCaptureG04Build(reopened, id, "source-020-physical-dice-reopened");
        var reopenedStored = await ReadStored(id);

        // assert
        reopenedStored.Should().Be(physicalStored);
        restored.Content.Should().Be(state.Content);
        restored.AbilityGeneration.Method.Should().Be("physical-dice");
        restored.AbilityGeneration.Rolls.Should().BeEmpty();
        restored.Abilities.Should().OnlyContain(ability => ability.Input == null);
        restored.Abilities.Single(ability => ability.Id == "constitution").IsFallback.Should().BeTrue();
        restored.Abilities.Single(ability => ability.Id == "constitution").Issue
            .Should().Contain("Required ability assignment is missing");
        restored.Selections.Single(selection => selection.Id == _selection)
            .RecordedAnswers.Select(answer => answer.AnswerId).Should().Equal(_fighter);
        var reopenedFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(reopenedStored.Composition));
        reopenedFacts.Inputs.Should().BeEmpty();
        reopenedFacts.Choices[_selection].Should().Equal(_fighter);
    }

    [TestMethod]
    public async Task Legacy020ReachableChoiceOrigins_RemainDormantAndRevalidateAcrossParentAndSourceWriters()
    {
        await UseReferenceHost();
        using var owner = await SignIn("owner");

        // arrange - reach two real Fighter child decisions under the exact 0.2.0 source pin
        using var create = await Write(owner, "/api/characters", new CreateCharacterRequest
        {
            RulesetId = "DND5E5",
            PackId = "srd-5.2.1",
            PackVersion = "0.2.0",
            CharacterElementId = "srd521:character:default",
            Name = "G04 dormant origin transitions"
        });
        create.StatusCode.Should().Be(HttpStatusCode.Created,
            await create.Content.ReadAsStringAsync(testContext.CancellationToken));
        var id = (await create.Content.ReadFromJsonAsync<CreateCharacterResponse>(
            testContext.CancellationToken))!.Id;
        var state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            0, Guid.NewGuid(), _selection, [_fighter]));
        var masterySelectionId = state.Selections.Single(selection =>
            selection.Id.EndsWith("/masteries", StringComparison.Ordinal)).Id;
        var mastery = state.Selections.Single(selection => selection.Id == masterySelectionId);
        mastery.Options.Should().Contain(option => option.Id == _masteryAnswers[0]);
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), masterySelectionId, []));
        var styleSelectionId = state.Selections.Single(selection =>
            selection.Id.EndsWith("/fighting-style", StringComparison.Ordinal)).Id;
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), styleSelectionId, ["srd521:fighting-style:defense"]));
        var sourcePin = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var sourceRules = (BuildRules)_host.Services.GetRequiredService<ICharacterBuildPolicyResolver>()
            .Required("DND5E5", sourcePin);
        var activeStored = await ReadStored(id);
        var activeFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(activeStored.Composition));
        activeFacts.Choices[masterySelectionId].Should().BeEmpty();
        activeFacts.Choices[styleSelectionId].Should().Equal("srd521:fighting-style:defense");

        // act - submit a fabricated origin and an answer from the wrong real origin
        var forgedSelectionId = $"{_selection}/srd521:class:fighter/not-declared";
        using var forgedOrigin = await Write(owner, $"/api/characters/{id}/choices",
            new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), forgedSelectionId,
                [_masteryAnswers[0]]));
        var forgedOriginBody = await forgedOrigin.Content.ReadAsStringAsync(testContext.CancellationToken);
        testContext.WriteLine($"G04 current-writer rejected-origin HTTP {(int)forgedOrigin.StatusCode} body: {forgedOriginBody}");
        forgedOrigin.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        using var crossOriginAnswer = await Write(owner, $"/api/characters/{id}/choices",
            new RecordCharacterChoiceRequest(state.Revision, Guid.NewGuid(), styleSelectionId,
                [_masteryAnswers[0]]));
        var crossOriginBody = await crossOriginAnswer.Content.ReadAsStringAsync(testContext.CancellationToken);
        testContext.WriteLine($"G04 current-writer rejected-cross-origin-answer HTTP {(int)crossOriginAnswer.StatusCode} body: {crossOriginBody}");
        crossOriginAnswer.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadStored(id)).Should().Be(activeStored);

        // assert - structural validation alone accepts an unknown retained key and projects it dormant,
        // so that projection cannot certify historical writer reachability or corruption
        var unknownChoices = activeFacts.Choices.ToDictionary(pair => pair.Key, pair => pair.Value,
            StringComparer.Ordinal);
        unknownChoices[forgedSelectionId] = [_masteryAnswers[0]];
        var unknownFacts = new BuildFacts(unknownChoices, activeFacts.Inputs, activeFacts.Receipts,
            activeFacts.ArmorId, activeFacts.WeaponId, activeFacts.AbilityGeneration,
            activeFacts.OptionOverrides, activeFacts.SourceIds, activeFacts.Advancement, activeFacts.WieldIntents);
        var unknownComposition = new CharacterComposition(new BuildPart("awaiting-choices"), unknownFacts);
        sourceRules.Validate(unknownComposition);
        sourceRules.View(unknownComposition).RetainedAnswers.Should().ContainSingle(answer =>
            answer.DecisionId == forgedSelectionId && answer.AnswerId == _masteryAnswers[0]
            && answer.State == AnswerState.Dormant);
        testContext.WriteLine($"G04 unknown-origin structural validation: accepted; projection: {forgedSelectionId}={AnswerState.Dormant}");

        // act - remove the Fighter parent through its current source Selection
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), _selection, []));

        // assert - parent and empty child presence remain persisted; the nonempty child is dormant
        var parentRemovedStored = await ReadStored(id);
        var parentRemovedFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            parentRemovedStored.Composition));
        parentRemovedFacts.Choices[_selection].Should().BeEmpty();
        parentRemovedFacts.Choices[masterySelectionId].Should().BeEmpty();
        parentRemovedFacts.Choices[styleSelectionId].Should().Equal("srd521:fighting-style:defense");
        state.Selections.Should().NotContain(selection =>
            selection.Id == masterySelectionId || selection.Id == styleSelectionId);
        state.RetainedAnswers.Should().ContainSingle(answer =>
            answer.DecisionId == styleSelectionId && answer.AnswerId == "srd521:fighting-style:defense"
            && answer.State == "dormant");
        state.RetainedAnswers.Should().NotContain(answer => answer.DecisionId == masterySelectionId);
        testContext.WriteLine($"G04 parent-removed source Composition body: {parentRemovedStored.Composition}");
        await ReadAndCaptureG04Build(owner, id, "source-020-fighter-parent-removed");

        // act - reopen after the parent removal, then restore the exact declared Fighter parent
        await UseReferenceHost();
        using var reopened = await SignIn("owner");
        var dormant = await ReadG04Build(reopened, id);
        dormant.RetainedAnswers.Should().ContainSingle(answer =>
            answer.DecisionId == styleSelectionId && answer.AnswerId == "srd521:fighting-style:defense"
            && answer.State == "dormant");
        state = await Action(reopened, id, "choices", new RecordCharacterChoiceRequest(
            dormant.Revision, Guid.NewGuid(), _selection, [_fighter]));

        // assert - the original exact child identity is reoffered; its empty/nonempty facts persist appropriately
        state.Selections.Single(selection => selection.Id == masterySelectionId)
            .RecordedAnswers.Should().BeEmpty();
        state.Selections.Single(selection => selection.Id == styleSelectionId)
            .RecordedAnswers.Select(answer => answer.AnswerId).Should().Equal("srd521:fighting-style:defense");
        state.RetainedAnswers.Single(answer => answer.DecisionId == styleSelectionId)
            .State.Should().Be("active");
        var parentRestoredStored = await ReadStored(id);
        var parentRestoredFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            parentRestoredStored.Composition));
        parentRestoredFacts.Choices[masterySelectionId].Should().BeEmpty();
        parentRestoredFacts.Choices[styleSelectionId].Should().Equal("srd521:fighting-style:defense");

        // act - filter the only real Source, reopen, and restore it through the production source writer
        state = await Action(reopened, id, "sources", new SetCharacterSourcesRequest(
            state.Revision, Guid.NewGuid(), []));
        var sourceRemovedStored = await ReadStored(id);
        var sourceRemovedFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            sourceRemovedStored.Composition));
        sourceRemovedFacts.SourceIds.Should().BeEmpty();
        sourceRemovedFacts.Choices.Should().BeEquivalentTo(parentRestoredFacts.Choices);
        state.RetainedAnswers.Should().ContainSingle(answer =>
            answer.DecisionId == _selection && answer.AnswerId == _fighter && answer.State == "invalid")
            .Which.Reasons.Should().Contain(reason => reason.Code == "candidate.source-excluded");
        state.RetainedAnswers.Should().Contain(answer =>
            answer.DecisionId == styleSelectionId
            && answer.AnswerId == "srd521:fighting-style:defense" && answer.State == "dormant");
        state.RetainedAnswers.Should().NotContain(answer => answer.DecisionId == masterySelectionId);
        testContext.WriteLine($"G04 source-filtered source Composition body: {sourceRemovedStored.Composition}");
        await ReadAndCaptureG04Build(reopened, id, "source-020-source-filtered");

        await UseReferenceHost();
        using var sourceReopened = await SignIn("owner");
        var sourceDormant = await ReadG04Build(sourceReopened, id);
        sourceDormant.RetainedAnswers.Should().ContainSingle(answer =>
            answer.DecisionId == _selection && answer.AnswerId == _fighter && answer.State == "invalid")
            .Which.Reasons.Should().Contain(reason => reason.Code == "candidate.source-excluded");
        sourceDormant.RetainedAnswers.Should().Contain(answer =>
            answer.DecisionId == styleSelectionId
            && answer.AnswerId == "srd521:fighting-style:defense" && answer.State == "dormant");
        state = await Action(sourceReopened, id, "sources", new SetCharacterSourcesRequest(
            sourceDormant.Revision, Guid.NewGuid(), ["source:srd-5.2.1"]));

        // assert
        state.Content.Should().Be(new CharacterBuildContentResponse(
            "srd-5.2.1", "0.2.0", "srd521:character:default"));
        state.Selections.Single(selection => selection.Id == masterySelectionId)
            .RecordedAnswers.Should().BeEmpty();
        state.Selections.Single(selection => selection.Id == styleSelectionId)
            .RecordedAnswers.Select(answer => answer.AnswerId).Should().Equal("srd521:fighting-style:defense");
        state.RetainedAnswers.Single(answer => answer.DecisionId == _selection)
            .State.Should().Be("active");
        state.RetainedAnswers.Single(answer => answer.DecisionId == styleSelectionId)
            .State.Should().Be("active");
        var finalFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            (await ReadStored(id)).Composition));
        finalFacts.Choices[masterySelectionId].Should().BeEmpty();
        finalFacts.Choices[styleSelectionId].Should().Equal("srd521:fighting-style:defense");
        finalFacts.SourceIds.Should().Equal("source:srd-5.2.1");
    }

    [TestMethod]
    [DataRow("1.2.0")]
    [DataRow("1.3.0")]
    public async Task TargetSourceFiltering_RetainsEachMasteryAnswerOnceInOrder(string version)
    {
        await UseMasteryHost(version);
        using var owner = await SignIn("owner");
        var id = await CreateMasteryCharacter(owner, version);

        // arrange
        var state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            0, Guid.NewGuid(), _selection, [_fighter]));
        var entry = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            (await ReadStored(id)).Composition)).Advancement!.Entries.Single();
        var selectionId = FighterChoiceIdentity.Selection(Guid.Parse(entry.EntryId),
            [entry.GrantOccurrence, entry.ClassElementId], "masteries");
        var answers = new[] { _masteryAnswers[1], _masteryAnswers[0] };
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), selectionId, answers));

        // act
        state = await Action(owner, id, "sources", new SetCharacterSourcesRequest(
            state.Revision, Guid.NewGuid(), []));

        // assert
        BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            (await ReadStored(id)).Composition)).Advancement!.ClassChoices.Should()
            .ContainSingle(choice => choice.DecisionId == "masteries")
            .Which.Answers.Should().Equal(answers);
        var retained = state.RetainedAnswers.Where(answer => answer.DecisionId == selectionId).ToArray();
        retained.Select(answer => answer.AnswerId).Should().Equal(answers);
        retained.Should().OnlyContain(answer => answer.State == "dormant");
    }

    [TestMethod]
    public async Task Target130MasteryAnswers_ExposeEmptyPartialEditedAndSourceFilteredIntent()
    {
        await UseMasteryHost("1.3.0");
        using var owner = await SignIn("owner");
        var id = await CreateMasteryCharacter(owner, "1.3.0");

        // arrange - reach the actual level-one Fighter mastery Selection
        var state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            0, Guid.NewGuid(), _selection, [_fighter]));
        var entry = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            (await ReadStored(id)).Composition)).Advancement!.Entries.Single();
        var selectionId = FighterChoiceIdentity.Selection(Guid.Parse(entry.EntryId),
            [entry.GrantOccurrence, entry.ClassElementId], "masteries");
        var mastery = state.Selections.Single(selection => selection.Id == selectionId);
        mastery.Count.Should().Be(3);

        // act - submit an empty target mastery answer
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), selectionId, []));

        // assert - target stores no empty ClassChoice
        BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            (await ReadStored(id)).Composition)).Advancement!.ClassChoices.Should().BeEmpty();
        state.Selections.Single(selection => selection.Id == selectionId).RecordedAnswers.Should().BeEmpty();
        await CaptureG04CompositionAsync("target-130-empty-mastery", id);

        // act - save a partial answer and replace it with an ordered pair
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), selectionId, [_masteryAnswers[0]]));
        state.Selections.Single(selection => selection.Id == selectionId)
            .RecordedAnswers.Select(answer => answer.AnswerId).Should().Equal(_masteryAnswers[0]);
        await CaptureG04CompositionAsync("target-130-partial-mastery", id);
        var editedAnswers = new[] { _masteryAnswers[1], _masteryAnswers[0] };
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), selectionId, editedAnswers));

        // assert
        var editedChoice = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            (await ReadStored(id)).Composition)).Advancement!.ClassChoices.Should()
            .ContainSingle(choice => choice.DecisionId == "masteries").Subject;
        editedChoice.Answers.Should().Equal(editedAnswers);
        var activeEnvelope = await ReadMasteryEnvelope(owner, id);
        AssertMasteryAnnotations(activeEnvelope, selectionId, entry, editedAnswers, "active");
        var occurrenceIds = activeEnvelope.ChoiceAnnotations.RetainedAnswers
            .Where(answer => answer.DecisionId == selectionId)
            .Select(answer => answer.AnswerOccurrenceId).ToArray();
        await CaptureG04CompositionAsync("target-130-edited-mastery", id);

        // act - filter out its declared Source, then restore it
        state = await Action(owner, id, "sources", new SetCharacterSourcesRequest(
            state.Revision, Guid.NewGuid(), []));

        // assert - project the saved answers once, in their original order
        var filteredAnswers = state.RetainedAnswers
            .Where(answer => answer.DecisionId == selectionId).ToArray();
        filteredAnswers.Select(answer => answer.AnswerId).Should().Equal(editedAnswers);
        var filteredStates = filteredAnswers.Select(answer => answer.State).ToArray();
        filteredStates.Should().OnlyContain(value => value == "dormant");
        testContext.WriteLine(
            $"G04 target 1.3.0 source-filtered mastery projection: {string.Join(",", filteredAnswers.Select(answer => $"{answer.AnswerId}:{answer.State}"))}");
        BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            (await ReadStored(id)).Composition)).Advancement!.ClassChoices.Should()
            .ContainSingle(choice => choice.DecisionId == "masteries")
            .Which.Answers.Should().Equal(editedAnswers);
        var dormantEnvelope = await ReadMasteryEnvelope(owner, id);
        dormantEnvelope.Build.RetainedAnswers.Where(answer => answer.DecisionId == selectionId)
            .Select(answer => answer.AnswerId).Should().Equal(editedAnswers);
        dormantEnvelope.Build.RetainedAnswers.Where(answer => answer.DecisionId == selectionId)
            .Should().OnlyContain(answer => answer.State == "dormant");
        dormantEnvelope.ChoiceAnnotations.RetainedAnswers
            .Where(answer => answer.DecisionId == selectionId)
            .Select(answer => answer.AnswerOccurrenceId).Should().Equal(occurrenceIds);
        await CaptureG04CompositionAsync("target-130-source-filtered-mastery", id);

        // act - reopen while dormant, then restore the Source
        await UseMasteryHost("1.3.0");
        using var reopened = await SignIn("owner");
        var reopenedEnvelope = await ReadMasteryEnvelope(reopened, id);
        reopenedEnvelope.Build.RetainedAnswers.Where(answer => answer.DecisionId == selectionId)
            .Select(answer => (answer.AnswerId, answer.State))
            .Should().Equal(editedAnswers.Select(answer => (answer, "dormant")));
        reopenedEnvelope.ChoiceAnnotations.RetainedAnswers
            .Where(answer => answer.DecisionId == selectionId)
            .Select(answer => answer.AnswerOccurrenceId).Should().Equal(occurrenceIds);
        state = await Action(reopened, id, "sources", new SetCharacterSourcesRequest(
            state.Revision, Guid.NewGuid(), ["source:srd-5.2.1"]));

        // assert
        var restoredAnswers = state.RetainedAnswers.Where(answer => answer.DecisionId == selectionId).ToArray();
        restoredAnswers.Select(answer => answer.AnswerId).Should().Equal(editedAnswers);
        restoredAnswers
            .Should().OnlyContain(answer => answer.State == "active");
        var restoredEnvelope = await ReadMasteryEnvelope(reopened, id);
        AssertMasteryAnnotations(restoredEnvelope, selectionId, entry, editedAnswers, "active");
        restoredEnvelope.ChoiceAnnotations.RetainedAnswers
            .Where(answer => answer.DecisionId == selectionId)
            .Select(answer => answer.AnswerOccurrenceId).Should().Equal(occurrenceIds);
        await CaptureG04CompositionAsync("target-130-restored-mastery", id);
    }

    [TestMethod]
    public async Task Target130SoldierReceipt_KeepsExactDiceItemAfterGamingSetChoiceChanges()
    {
        await UseMasteryHost("1.3.0");
        using var owner = await SignIn("owner");
        var id = await CreateMasteryCharacter(owner, "1.3.0");

        // arrange - choose Soldier, Dice and its item-bearing package
        var state = await ReadG04Build(owner, id);
        state.Content.Should().Be(new CharacterBuildContentResponse(
            "srd-5.2.1-f05", "1.3.0", "srd521:character:default"));
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), "srd521:character:default/background",
            ["srd521:background:soldier"]));
        var gamingSet = state.Selections.Single(selection => selection.Id.EndsWith(
            "/gaming-set", StringComparison.Ordinal));
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), gamingSet.Id, ["srd521:gaming-set:dice"]));
        var equipment = state.Selections.Single(selection => selection.Id.EndsWith(
            "/equipment", StringComparison.Ordinal));
        var package = equipment.Options.Single(option => option.Id == "srd521:soldier-package:a");
        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), equipment.Id, [package.Id]));

        // act - claim once, then change the current Choice to Dragonchess
        state = await Action(owner, id, "equipment-claims",
            new ClaimCharacterEquipmentRequest(state.Revision, Guid.NewGuid(), equipment.Id));
        var claimedStored = await ReadStored(id);
        var claimedFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            claimedStored.Composition));
        var originalReceipt = claimedFacts.Receipts.Should().ContainSingle().Subject;

        // assert - the targetSelection declaration resolved to a Dice Owned Item with stable identity
        originalReceipt.SelectionId.Should().Be(equipment.Id);
        originalReceipt.OptionId.Should().Be(package.Id);
        originalReceipt.Gold.Should().Be(14);
        originalReceipt.Items.Select(item => (item.Id, item.ElementId, item.Quantity)).Should().Equal(
            (equipment.Id + "/item-0", "srd521:item:spear", 1),
            (equipment.Id + "/item-1", "srd521:item:shortbow", 1),
            (equipment.Id + "/item-2", "srd521:item:arrows", 20),
            (equipment.Id + "/item-3", "srd521:gaming-set:dice", 1),
            (equipment.Id + "/item-4", "srd521:item:healers-kit", 1),
            (equipment.Id + "/item-5", "srd521:item:quiver", 1),
            (equipment.Id + "/item-6", "srd521:item:travelers-clothes", 1));
        await CaptureG04CompositionAsync("target-130-soldier-dice-receipt", id);

        state = await Action(owner, id, "choices", new RecordCharacterChoiceRequest(
            state.Revision, Guid.NewGuid(), gamingSet.Id, ["srd521:gaming-set:dragonchess"]));

        // assert
        state.Selections.Single(selection => selection.Id == gamingSet.Id)
            .RecordedAnswers.Select(answer => answer.AnswerId).Should().Equal("srd521:gaming-set:dragonchess");
        state.EquipmentClaims.Single(claim => claim.SelectionId == equipment.Id).Claimed.Should().BeTrue();
        state.OwnedItems.Should().Contain(item =>
            item.Id == equipment.Id + "/item-3"
            && item.Name == "Dice"
            && item.Quantity == 1);
        var changedFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            (await ReadStored(id)).Composition));
        changedFacts.Choices[gamingSet.Id].Should().Equal("srd521:gaming-set:dragonchess");
        changedFacts.Receipts.Should().ContainSingle().Which.Should().BeEquivalentTo(originalReceipt);
        changedFacts.Receipts.Single().Items.Single(item => item.Id == equipment.Id + "/item-3")
            .ElementId.Should().Be("srd521:gaming-set:dice");
        await CaptureG04CompositionAsync("target-130-soldier-dice-receipt-after-choice-edit", id);

        // act - reopen the saved target Character through the same production host and storage
        await UseMasteryHost("1.3.0");
        using var reopened = await SignIn("owner");
        var restored = await ReadG04Build(reopened, id);

        // assert
        restored.Content.Should().Be(state.Content);
        restored.Selections.Single(selection => selection.Id == gamingSet.Id)
            .RecordedAnswers.Select(answer => answer.AnswerId).Should().Equal("srd521:gaming-set:dragonchess");
        restored.OwnedItems.Should().Contain(item =>
            item.Id == equipment.Id + "/item-3"
            && item.Name == "Dice"
            && item.Quantity == 1);
        var restoredFacts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(
            (await ReadStored(id)).Composition));
        restoredFacts.Receipts.Should().ContainSingle().Which.Should().BeEquivalentTo(originalReceipt);
        restoredFacts.Receipts.Single().Items.Single(item => item.Id == equipment.Id + "/item-3")
            .ElementId.Should().Be("srd521:gaming-set:dice");
    }

    private async Task UseReferenceHost()
    {
        await _host.DisposeAsync();
        _host = (await new IntegrationHostBuilder()
            .WithIsolatedApplicationStorageAsync(_directory, testContext.CancellationToken))
            .WithDriverAssemblies(typeof(IntegrationHost).Assembly)
            .WithRealAuthentication()
            .Build();
    }

    private async Task<CharacterBuildResponse> ReadG04Build(HttpClient browser, Guid id)
    {
        return (await browser.GetFromJsonAsync<CharacterBuildResponse>(
            $"/api/characters/{id}/build", testContext.CancellationToken))!;
    }

    private async Task<CharacterBuildResponse> ReadAndCaptureG04Build(
        HttpClient browser, Guid id, string label)
    {
        using var response = await browser.GetAsync(
            $"/api/characters/{id}/build", testContext.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(testContext.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        testContext.WriteLine($"G04 {label} GET /api/characters/{id}/build body: {body}");
        return JsonSerializer.Deserialize<CharacterBuildResponse>(
            body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private async Task CaptureG04CompositionAsync(string name, Guid id)
    {
        var directory = Environment.GetEnvironmentVariable("STARLIGHTS_G04_EVIDENCE_DIRECTORY");
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        var composition = (await ReadStored(id)).Composition;
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{name}.json");
        await File.WriteAllBytesAsync(path, Encoding.UTF8.GetBytes(composition),
            testContext.CancellationToken);
        testContext.WriteLine($"G04 {name}: {path}");
    }
}

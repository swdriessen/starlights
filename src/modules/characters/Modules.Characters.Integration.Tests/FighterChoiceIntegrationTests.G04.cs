using System.Net;
using System.Net.Http.Json;
using System.Text;
using AwesomeAssertions;
using Starlights.Integration;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Integration.Tests;

public sealed partial class FighterChoiceIntegrationTests
{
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

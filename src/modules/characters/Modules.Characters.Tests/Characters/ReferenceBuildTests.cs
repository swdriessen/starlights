using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Abilities;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class ReferenceBuildTests
{
    private static readonly CharacterContentBinding _content = new("srd-5.2.1", "0.2.0", "srd521:character:default");
    private static readonly CharacterContentBinding _probeContent = new("test:reference-probe", "0.2.0", "srd521:character:default");

    [TestMethod]
    public void RejectedNamedOperations_LeaveTheAggregateUnchanged_AndFactsCannotBeMutated()
    {
        var rules = Rules();
        var character = Character.Create(Guid.NewGuid(), "Original", new(rules, _content, rules.Initialize(_content)));
        var original = character.Build;
        var invalid = () => character.RecordChoice(rules, "not-offered", ["srd521:class:fighter"], TestEditAcceptance.Candidate);
        invalid.Should().Throw<ArgumentException>();
        character.Build.Should().BeSameAs(original);
        var badArray = () => character.AssignAbilityScores(rules, new Dictionary<string,int> { ["strength"] = 15, ["dexterity"] = 15 }, TestEditAcceptance.Candidate);
        badArray.Should().Throw<ArgumentException>();
        character.Build.Should().BeSameAs(original);
        var badEquipment = () => character.Equip(rules, "unowned", null, TestEditAcceptance.Candidate);
        badEquipment.Should().Throw<ArgumentException>();
        character.Build.Should().BeSameAs(original);
        var inputs = new Dictionary<string,int> { ["strength"] = 15 };
        character.AssignAbilityScores(rules, inputs, TestEditAcceptance.Candidate);
        inputs["strength"] = 8;
        BuildRules.Facts(character.Build!.Composition).Inputs["strength"].Should().Be(15);
    }

    [TestMethod]
    public void Calculation_ReadsAuthoredContent_NotReferenceConstants()
    {
        var json = Json().Replace("\"value\":30", "\"value\":35", StringComparison.Ordinal);
        var rules = new BuildRules(LoadContentPack(Probe(json)), _probeContent);
        var character = Character.Create(Guid.NewGuid(), "Changed content", new(rules, _probeContent, rules.Initialize(_probeContent)));
        character.RecordChoice(rules, _content.CharacterElementId + "/species", ["srd521:species:human"], TestEditAcceptance.Candidate);
        rules.View(character.Build!.Composition).Statistics.Single(statistic => statistic.Id == "speed").Value.Should().Be(35);
    }

    [TestMethod]
    public void NumericExpressions_AreBounded_AndUnresolvedInputsDoNotBecomeZero()
    {
        NumericExpression.Parse("floor((17 - 10) / 2)").Evaluate(_ => null).Should().Be(3);
        NumericExpression.Parse("missing.score + 2").Evaluate(_ => null).Should().BeNull();
        NumericExpression.Parse("5 / 0").Evaluate(_ => null).Should().BeNull();
        var script = () => NumericExpression.Parse("System.IO.File.Delete('secret')");
        script.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void CanonicalComposition_PreservesSerializedShapeAndReadsOriginalPayload()
    {
        var rules = new BuildRules(LoadContentPack(Json()), _content);
        var composition = rules.Initialize(_content).Should().BeOfType<CharacterComposition>().Subject;
        var serialized = JsonSerializer.Serialize(composition);
        using var serializedJson = JsonDocument.Parse(serialized);
        serializedJson.RootElement.TryGetProperty("Build", out var build).Should().BeTrue();
        build.GetProperty("Stage").GetString().Should().Be("awaiting-choices");
        serializedJson.RootElement.TryGetProperty("Facts", out _).Should().BeTrue();
        var restored = JsonSerializer.Deserialize<CharacterComposition>(serialized);
        restored.Should().NotBeNull();
        restored!.Build.Stage.Should().Be("awaiting-choices");
        restored.Facts!.Inputs.Should().BeEquivalentTo(composition.Facts!.Inputs);

        var original = JsonSerializer.Deserialize<CharacterComposition>("""{"Build":{"Stage":"awaiting-choices"}}""");
        original.Should().NotBeNull();
        original!.Build.Stage.Should().Be("awaiting-choices");
        original.Facts.Should().BeNull();
    }

    [TestMethod]
    public void CanonicalComposition_ReadsPersistedFactsAndDice()
    {
        const string payload = """
            {"Build":{"Stage":"awaiting-choices"},"Facts":{"Choices":{"species":["human"]},
            "Inputs":{"strength":15},"Receipts":[{"SelectionId":"equipment","OptionId":"pack","Gold":10,
            "Items":[{"Id":"owned-1","ElementId":"armor","Quantity":1}]}],"ArmorId":"owned-1","WeaponId":null,
            "AbilityGeneration":{"Method":"application-rolls","Rolls":[{"Dice":[6,6,6,1]},{"Dice":[5,5,5,1]},
            {"Dice":[4,4,4,1]},{"Dice":[3,3,3,1]},{"Dice":[2,2,2,1]},{"Dice":[1,1,1,1]}]}}}
            """;

        var composition = JsonSerializer.Deserialize<CharacterComposition>(payload);
        composition.Should().NotBeNull();
        var facts = composition!.Facts;
        facts.Should().NotBeNull();
        facts!.Choices["species"].Should().Equal("human");
        facts.Inputs["strength"].Should().Be(15);
        facts.Receipts.Should().ContainSingle().Which.Items.Should().ContainSingle()
            .Which.ElementId.Should().Be("armor");
        facts.ArmorId.Should().Be("owned-1");
        facts.AbilityGeneration.Method.Should().Be("application-rolls");
        facts.AbilityGeneration.Rolls.Select(roll => roll.Total).Should().Equal(18, 15, 12, 9, 6, 3);
    }

    [TestMethod]
    public void Content_RejectsUnknownRequiredContractsAndMissingReferences()
    {
        foreach (var json in new[]
        {
            Json().Replace("\"kind\":\"armor\"", "\"kind\":\"unsupported\"", StringComparison.Ordinal),
            Json().Replace("\"target\":\"srd521:ability:strength\"", "\"target\":\"missing:ability:strength\"", StringComparison.Ordinal),
            Json().Replace("\"kind\":\"grant\"", "\"kind\":\"unsupported\"", StringComparison.Ordinal),
            Json().Replace("\"value\":30", "\"value\":\"unknown.statistic\"", StringComparison.Ordinal),
            Json().Replace("Gain Heroic Inspiration after a Long Rest.", "<script>alert(1)</script>", StringComparison.Ordinal),
            Json().Replace("Gain Heroic Inspiration after a Long Rest.", "![external](https://example.invalid/image)", StringComparison.Ordinal),
            Json().Replace("Gain Heroic Inspiration after a Long Rest.", "::: sidebar Unsupported", StringComparison.Ordinal)
        })
        {
            var parse = () => LoadContentPack(Probe(json));
            parse.Should().Throw<InvalidOperationException>();
        }
    }

    [TestMethod]
    public void Content_RejectsDuplicateElementIdentitiesAndWrongRuleset()
    {
        var duplicateJson = Json().Replace(
            "\"id\":\"srd521:species:human\"",
            "\"id\":\"srd521:ability:strength\"",
            StringComparison.Ordinal);
        var parseDuplicate = () => LoadContentPack(duplicateJson);
        parseDuplicate.Should().Throw<InvalidOperationException>()
            .WithMessage("*Content contains duplicate Element identities.*");

        var wrongRulesetJson = Json().Replace(
            "\"ruleset\":\"DND5E5\"",
            "\"ruleset\":\"TEST\"",
            StringComparison.Ordinal);
        var parseWrongRuleset = () => LoadContentPack(wrongRulesetJson);
        parseWrongRuleset.Should().Throw<InvalidOperationException>()
            .WithMessage("*selected Ruleset content interpreter is unavailable*");
    }

    [TestMethod]
    [DataRow("grant")]
    [DataRow("unreachable")]
    public void ContentInterpreter_RejectsUnconditionalGrantCycles(string kind)
    {
        var original = Json();
        var json = kind switch
        {
            "grant" => original.Replace(
                "\"id\":\"strength\",\"kind\":\"grant\",\"target\":\"srd521:ability:strength\"",
                "\"id\":\"strength\",\"kind\":\"grant\",\"target\":\"srd521:character:default\"",
                StringComparison.Ordinal),
            _ => original.Replace(
                "\"id\":\"srd521:item:flail\",\"name\":\"Flail\",\"type\":\"item\",\"ruleset\":\"DND5E5\",\"rules\":[]",
                "\"id\":\"srd521:item:flail\",\"name\":\"Flail\",\"type\":\"item\",\"ruleset\":\"DND5E5\",\"rules\":[{\"id\":\"loop\",\"kind\":\"grant\",\"target\":\"srd521:item:flail\"}]",
                StringComparison.Ordinal)
        };
        json.Should().NotBe(original);
        var interpreter = new ContentPackInterpreter();
        var document = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(Probe(json));

        var interpret = () => interpreter.Interpret(document);

        interpret.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    [DataRow("explicit-option")]
    [DataRow("type-option")]
    public void SelectionCyclesAreReportedOnlyWhenSelected(string kind)
    {
        var original = Json();
        var json = kind == "explicit-option"
            ? original.Replace(
                "\"ids\":[\"srd521:language:dwarvish\",\"srd521:language:elvish\"]",
                "\"ids\":[\"srd521:character:default\"]", StringComparison.Ordinal)
            : original.Replace(
                "\"id\":\"size\",\"kind\":\"selection\",\"options\":{\"type\":\"size\"}",
                "\"id\":\"size\",\"kind\":\"selection\",\"options\":{\"type\":\"species\"}",
                StringComparison.Ordinal);
        json.Should().NotBe(original);
        var pack = LoadContentPack(Probe(json));
        const string root = "srd521:character:default";
        var choices = new Dictionary<string, IReadOnlyList<string>>();
        BuildOccurrenceGraph Graph()
        {
            var facts = new BuildFacts(choices, new Dictionary<string, int>(), [], null, null);
            var graph = new BuildOccurrenceGraph(pack,
                BuildEvaluationIntent.FromCompositionFacts(facts, ["source:test"]), null, _ => false, _ => true);
            graph.Apply(root, root, 0);
            return graph;
        }

        Graph().RecursiveEdges.Should().BeEmpty();
        if (kind == "explicit-option")
        {
            choices[$"{root}/languages"] = [root];
        }
        else
        {
            choices[$"{root}/species"] = ["srd521:species:human"];
            choices[$"{root}/species/srd521:species:human/size"] = ["srd521:species:human"];
        }
        Graph().RecursiveEdges.Should().ContainSingle();
    }

    [TestMethod]
    public void BuildRules_RequiresTheExactPackPinAndACharacterRoot()
    {
        var pack = LoadContentPack(Json());
        var wrongVersion = () => new BuildRules(pack,
            new CharacterContentBinding(_content.PackId, "0.1.0", _content.CharacterElementId));
        var nonCharacterRoot = () => new BuildRules(pack,
            new CharacterContentBinding(_content.PackId, _content.PackVersion, "srd521:species:human"));

        wrongVersion.Should().Throw<InvalidOperationException>()
            .WithMessage("*does not match the exact Character content pin*");
        nonCharacterRoot.Should().Throw<InvalidOperationException>()
            .WithMessage("*D&D mechanics content contains an unsupported or invalid declaration*");
    }

    [TestMethod]
    public void LaterGrant_RetainsButDoesNotApplyANowIneligibleSelectionAnswer()
    {
        var rules = Rules();
        var character = Character.Create(Guid.NewGuid(), "Retained intent", new(rules, _content, rules.Initialize(_content)));
        character.RecordChoice(rules, _content.CharacterElementId + "/species", ["srd521:species:human"], TestEditAcceptance.Candidate);
        var featSelection = _content.CharacterElementId + "/species/srd521:species:human/versatile";
        character.RecordChoice(rules, featSelection, ["srd521:origin-feat:savage-attacker"], TestEditAcceptance.Candidate);
        character.RecordChoice(rules, _content.CharacterElementId + "/background", ["srd521:background:soldier"], TestEditAcceptance.Candidate);
        var view = rules.View(character.Build!.Composition);
        var retained = view.Selections.Single(selection => selection.Id == featSelection);
        retained.Answers.Should().Equal("srd521:origin-feat:savage-attacker");
        retained.Options.Should().NotContain(option => option.Id == "srd521:origin-feat:savage-attacker");
        view.Entries.Should().ContainSingle(entry => entry.Name == "Savage Attacker");
        view.BuildComplete.Should().BeFalse();
    }

    private static BuildRules Rules()
    {
        return new(LoadContentPack(Json()), _content);
    }

    [TestMethod]
    public void AbilityGeneration_InitializesAssignmentsOnlyAtCreationOrMethodReplacement()
    {
        var rules = Rules();
        var character = Character.Create(Guid.NewGuid(), "Initial assignments", new(rules, _content, rules.Initialize(_content)));
        var initial = rules.View(character.Build!.Composition);
        initial.Abilities.Select(ability => ability.Id).Should().Equal("strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma");
        initial.Abilities.Select(ability => ability.Input).Should().Equal(15, 14, 13, 12, 10, 8);
        initial.Abilities.Should().OnlyContain(ability => !ability.IsFallback && ability.Issue == null);
        initial.BuildComplete.Should().BeFalse();
        character.AssignAbilityScores(rules, new Dictionary<string, int> { ["strength"] = 8 }, TestEditAcceptance.Candidate);
        character.ChangeAbilityGeneration(rules, "standard-array", false, TestEditAcceptance.Candidate);
        BuildRules.Facts(character.Build.Composition).Inputs.Should().BeEquivalentTo(new Dictionary<string, int> { ["strength"] = 8 });
        character.ChangeAbilityGeneration(rules, "point-buy", false, TestEditAcceptance.Candidate);
        var pointBuy = rules.View(character.Build.Composition);
        pointBuy.Abilities.Select(ability => ability.Input).Should().Equal(8, 8, 8, 8, 8, 8);
        pointBuy.PointsSpent.Should().Be(0);
        character.ChangeAbilityGeneration(rules, "physical-dice", false, TestEditAcceptance.Candidate);
        BuildRules.Facts(character.Build.Composition).Inputs.Should().BeEmpty();
        character.ChangeAbilityGeneration(rules, "standard-array", false, TestEditAcceptance.Candidate);
        rules.View(character.Build.Composition).Abilities.Select(ability => ability.Input).Should().Equal(15, 14, 13, 12, 10, 8);
        var legacy = new CharacterComposition(new BuildPart("awaiting-choices"), BuildFacts.Empty);
        rules.View(legacy).Abilities.Should().OnlyContain(ability => ability.Input == null && ability.IsFallback);
        rules.ChangeAbilityGeneration(legacy, "standard-array", false).Should().BeSameAs(legacy);
    }

    [TestMethod]
    [DataRow(8, 0, -1)]
    [DataRow(9, 1, -1)]
    [DataRow(10, 2, 0)]
    [DataRow(11, 3, 0)]
    [DataRow(12, 4, 1)]
    [DataRow(13, 5, 1)]
    [DataRow(14, 7, 2)]
    [DataRow(15, 9, 2)]
    public void PointBuy_UsesSrdCostsAndModifiers(int input, int cost, int modifier)
    {
        var rules = Rules();
        var character = Character.Create(Guid.NewGuid(), "Point buy", new(rules, _content, rules.Initialize(_content)));
        character.ChangeAbilityGeneration(rules, "point-buy", false, TestEditAcceptance.Candidate);
        character.AssignAbilityScores(rules, new Dictionary<string, int> { ["strength"] = input }, TestEditAcceptance.Candidate);
        var view = rules.View(character.Build!.Composition);
        view.PointsSpent.Should().Be(cost);
        view.Abilities.Single(ability => ability.Id == "strength").Modifier.Should().Be(modifier);
    }

    [TestMethod]
    public void RolledAllocation_RespectsDuplicateMultiplicity_AndRejectedGenerationIsAtomic()
    {
        var rules = Rules();
        AbilityRoll[] rolls = [new([1, 1, 1, 1]), new([6, 6, 6, 6]), new([1, 6, 6, 6]),
            new([2, 3, 4, 5]), new([2, 2, 2, 2]), new([3, 3, 3, 3])];
        var facts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<string, int>(), [],
            null, null, new("application-rolls", rolls));
        var character = Character.Create(Guid.NewGuid(), "Rolls", new(rules, _content, new CharacterComposition(new("awaiting-choices"), facts)));
        character.AssignAbilityScores(rules, new Dictionary<string, int> { ["strength"] = 18, ["dexterity"] = 18, ["constitution"] = 3,
            ["intelligence"] = 12, ["wisdom"] = 6, ["charisma"] = 9 }, TestEditAcceptance.Candidate);
        rules.View(character.Build!.Composition).Abilities.Select(ability => ability.Modifier).Should().Equal(4, 4, -4, 1, -2, -1);
        var before = character.Build;
        var excessive = () => character.AssignAbilityScores(rules, new Dictionary<string, int>
            { ["strength"] = 18, ["dexterity"] = 18, ["constitution"] = 18 }, TestEditAcceptance.Candidate);
        excessive.Should().Throw<ArgumentException>();
        character.Build.Should().BeSameAs(before);
        var badMethod = () => character.ChangeAbilityGeneration(rules, "unknown", false, TestEditAcceptance.Candidate);
        badMethod.Should().Throw<ArgumentException>();
        var invalidReroll = () => character.ChangeAbilityGeneration(rules, "point-buy", true, TestEditAcceptance.Candidate);
        invalidReroll.Should().Throw<ArgumentException>();
        character.Build.Should().BeSameAs(before);
        character.ChangeAbilityGeneration(rules, "physical-dice", false, TestEditAcceptance.Candidate);
        character.ChangeAbilityGeneration(rules, "application-rolls", false, TestEditAcceptance.Candidate);
        rules.View(character.Build!.Composition).Abilities.Select(ability => ability.Input).Should().Equal(3, 18, 18, 12, 6, 9);
        BuildRules.Facts(character.Build.Composition).AbilityGeneration.Rolls.Should().BeEquivalentTo(rolls);
        character.ChangeAbilityGeneration(rules, "application-rolls", true, TestEditAcceptance.Candidate);
        var rerolled = BuildRules.Facts(character.Build.Composition);
        rules.View(character.Build.Composition).Abilities.Select(ability => ability.Input)
            .Should().Equal(rerolled.AbilityGeneration.Rolls.Select(roll => (int?)roll.Total));
    }

    [TestMethod]
    public void AbilityFallback_IdentifiesAbsentDefaultsZeroAndInvalidRecordedInputs()
    {
        var json = Json().Replace("\"prefix\":\"strength\"", "\"prefix\":\"strength\",\"defaultInput\":8", StringComparison.Ordinal);
        var rules = new BuildRules(LoadContentPack(Probe(json)), _probeContent);
        var empty = BuildFacts.Empty;
        var viewFacts = new BuildFacts(empty.Choices, empty.Inputs, empty.Receipts, empty.ArmorId, empty.WeaponId,
            sourceIds: ["source:test"]);
        var view = rules.View(new CharacterComposition(new("awaiting-choices"), viewFacts));
        var strength = view.Abilities.Single(ability => ability.Id == "strength");
        strength.Input.Should().BeNull();
        strength.BaseScore.Should().Be(8);
        strength.Score.Should().Be(8);
        strength.Modifier.Should().Be(-1);
        strength.IsFallback.Should().BeTrue();
        strength.Issue.Should().Contain("missing");
        strength.Sources.Should().Contain(source => source.Contains("declared-default", StringComparison.Ordinal));
        var dexterity = view.Abilities.Single(ability => ability.Id == "dexterity");
        dexterity.Score.Should().Be(0);
        dexterity.BaseScore.Should().Be(0);
        view.BuildComplete.Should().BeFalse();
        view.SheetReady.Should().BeTrue();
        var invalidFacts = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(),
            new Dictionary<string, int> { ["strength"] = 0 }, [], null, null, sourceIds: ["source:test"]);
        var invalid = rules.View(new CharacterComposition(new("awaiting-choices"), invalidFacts)).Abilities.Single(ability => ability.Id == "strength");
        invalid.Input.Should().Be(0);
        invalid.BaseScore.Should().Be(0);
        invalid.IsFallback.Should().BeFalse();
        invalid.Score.Should().BeNull();
        invalid.Issue.Should().NotBeNull();
    }

    [TestMethod]
    public void AbilityMaximum_LimitsEffectiveScoreAndConsumersWithoutChangingInputOrIncreases()
    {
        var rules = Rules();
        var character = Character.Create(Guid.NewGuid(), "Limits", new(rules, _content, rules.Initialize(_content)));
        character.ChangeAbilityGeneration(rules, "physical-dice", false, TestEditAcceptance.Candidate);
        character.AssignAbilityScores(rules, new Dictionary<string, int> { ["strength"] = 18, ["constitution"] = 18 }, TestEditAcceptance.Candidate);
        character.RecordChoice(rules, _content.CharacterElementId + "/background", ["srd521:background:soldier"], TestEditAcceptance.Candidate);
        character.RecordChoice(rules, _content.CharacterElementId + "/background/srd521:background:soldier/ability-increases", ["srd521:soldier-increases:str-con"], TestEditAcceptance.Candidate);
        var strength = rules.View(character.Build!.Composition).Abilities.Single(ability => ability.Id == "strength");
        strength.Input.Should().Be(18);
        strength.OrdinaryScore.Should().Be(20);
        strength.Score.Should().Be(20);
        strength.Modifier.Should().Be(5);
        var limitedJson = Json().Replace("\"prefix\":\"strength\"", "\"prefix\":\"strength\",\"maximum\":19", StringComparison.Ordinal);
        var limitedRules = new BuildRules(LoadContentPack(Probe(limitedJson)), _probeContent);
        var probeComposition = limitedRules.SetSourceRestrictions(character.Build.Composition, ["source:test"]);
        var limitedView = limitedRules.View(probeComposition);
        var limited = limitedView.Abilities.Single(ability => ability.Id == "strength");
        limited.Input.Should().Be(18);
        limited.OrdinaryScore.Should().Be(20);
        limited.Score.Should().Be(19);
        limited.Modifier.Should().Be(4);
        limited.Sources.Should().Contain(source => source.Contains("str-con", StringComparison.Ordinal));
        limited.Sources.Should().Contain("DND5E5/maximum/19");
        limitedView.Statistics.Single(statistic => statistic.Id == "athletics").Value.Should().Be(4);
    }

    [TestMethod]
    public void UnansweredSelections_DoNotInventProficiencyOrMakeResolvedInputsUnavailable()
    {
        var rules = Rules();
        var character = Character.Create(Guid.NewGuid(), "Incomplete", new(rules, _content, rules.Initialize(_content)));
        character.AssignAbilityScores(rules, new Dictionary<string,int>
        { ["strength"] = 15, ["dexterity"] = 14, ["constitution"] = 13, ["intelligence"] = 8, ["wisdom"] = 10, ["charisma"] = 12 }, TestEditAcceptance.Candidate);
        var view = rules.View(character.Build!.Composition);
        view.BuildComplete.Should().BeFalse();
        view.SheetReady.Should().BeTrue();
        view.Statistics.Single(statistic => statistic.Id == "perception").Value.Should().Be(0);
        view.Statistics.Single(statistic => statistic.Id == "passive-perception").Value.Should().Be(10);
    }
    private static string Json()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream("Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static ContentPack LoadContentPack(string json)
    {
        var interpreter = new ContentPackInterpreter();
        var registry = new RulesetContentRegistry([interpreter]);
        var document = new ContentPackReader(registry).Read(json);
        return interpreter.Interpret(document);
    }

    private static string Probe(string json)
    {
        var pack = JsonNode.Parse(json)!.AsObject();
        pack["id"] = "test:reference-probe";
        pack["sources"] = new JsonArray(new JsonObject { ["id"] = "source:test", ["name"] = "Test Source" });
        foreach (var element in pack["elements"]!.AsArray())
        {
            element!["source"] = "source:test";
        }

        return pack.ToJsonString();
    }
}

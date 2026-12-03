using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class SuccessorToolProficiencyRuntimeTests
{
    private const string _root = "srd521:character:default";
    private const string _soldier = "srd521:background:soldier";
    private const string _dice = "srd521:gaming-set:dice";

    [TestMethod]
    public void SoldierChoiceProjectsTypedGrantAndPreservesBothNonStackingSources()
    {
        var root = Fixture("1.1.0", marker: true);
        Element(root, _root)["rules"]!.AsArray().Add(new JsonObject
        {
            ["id"] = "synthetic-dice-grant", ["kind"] = "grant", ["target"] = _dice
        });
        var pack = Interpret(root);
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", _root);
        var rules = new BuildRules(pack, binding);
        var composition = rules.Initialize(binding);
        composition = rules.RecordChoice(composition, $"{_root}/background", [_soldier]);
        var choice = $"{_root}/background/{_soldier}/gaming-set";
        rules.View(composition).Selections.Single(selection => selection.Id == choice)
            .Options.Select(option => option.Id).Should().Contain(_dice);
        composition = rules.RecordChoice(composition, choice, [_dice]);

        var view = rules.View(composition);
        var proficiency = view.ToolProficiencies.Should().ContainSingle().Subject;
        proficiency.ElementId.Should().Be(_dice);
        proficiency.Sources.Should().BeEquivalentTo(
            $"{_root}/synthetic-dice-grant", $"{choice}/{_dice}");
        view.Entries.Count(entry => entry.Name == "Dice proficiency").Should().Be(1);
        view.Entries.Should().ContainSingle(entry => entry.Name == "Dice" && entry.Description == "Tool proficiency");
    }

    [TestMethod]
    public void DisplayReminderAloneIsNotATypedProficiency()
    {
        var root = Fixture("1.1.0", marker: false);
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", _root);
        var pack = Interpret(root);
        var rules = new BuildRules(pack, binding);
        var composition = rules.RecordChoice(rules.Initialize(binding), $"{_root}/background", [_soldier]);
        composition = rules.RecordChoice(composition, $"{_root}/background/{_soldier}/gaming-set", [_dice]);
        rules.View(composition).ToolProficiencies.Should().BeEmpty();
        rules.View(composition).Entries.Should().NotContain(entry => entry.Description == "Tool proficiency");
    }

    [TestMethod]
    public void SyntheticSkilledChoicePersistsThreeMixedAnswersWithoutStackingAndRestoresDormantIntent()
    {
        const string human = "srd521:species:human";
        const string skilled = "synthetic:origin-feat:skilled";
        const string athletics = "srd521:skill:athletics";
        const string perception = "srd521:skill:perception";
        var root = Fixture("1.1.0", marker: true);
        Element(root, human)["rules"]!.AsArray()
            .Select(node => node!.AsObject()).Single(rule => rule["id"]!.GetValue<string>() == "versatile")
            ["options"]!["ids"]!.AsArray().Add(skilled);
        root["elements"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"synthetic:origin-feat:skilled","name":"Synthetic Skilled","type":"origin-feat",
             "ruleset":"DND5E5","source":"source:srd-5.2.1","rules":[],
             "properties":[{"kind":"feat-definition","category":"origin","repeatability":{"kind":"once"},
             "prerequisite":{"kind":"none"},"effects":[
             {"kind":"proficiency-choice","id":"training","count":3,"types":["skill","tool"]}]}]}
            """));
        root["elements"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"synthetic:tool:unmarked","name":"Unmarked tool","type":"tool",
             "ruleset":"DND5E5","source":"source:srd-5.2.1","rules":[]}
            """));
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", _root);
        var rules = new BuildRules(Interpret(root), binding);
        var composition = rules.Initialize(binding);
        composition = rules.RecordChoice(composition, $"{_root}/background", [_soldier]);
        composition = rules.RecordChoice(composition, $"{_root}/background/{_soldier}/gaming-set", [_dice]);
        composition = rules.RecordChoice(composition, $"{_root}/species", [human]);
        composition = rules.RecordChoice(composition, $"{_root}/species/{human}/versatile", [skilled]);
        var before = rules.View(composition);
        var training = before.Selections.Single(selection => selection.Id.StartsWith("dnd5e5-p1.", StringComparison.Ordinal));
        training.Count.Should().Be(3);
        training.Options.Select(option => option.Id).Should().Contain([athletics, perception, _dice]);
        training.Options.Select(option => option.Id).Should().NotContain("synthetic:tool:unmarked");
        Action unmarked = () => rules.RecordChoice(composition, training.Id, [athletics, perception, "synthetic:tool:unmarked"]);
        unmarked.Should().Throw<ArgumentException>();
        Action duplicate = () => rules.RecordChoice(composition, training.Id, [athletics, athletics, _dice]);
        duplicate.Should().Throw<ArgumentException>();
        composition = rules.RecordChoice(composition, training.Id, [athletics, perception, _dice]);
        var after = rules.View(composition);
        after.Selections.Single(selection => selection.Id == training.Id).AnswerStatuses
            .Should().OnlyContain(answer => answer.State == Starlights.Modules.Characters.Domain.Building.AnswerState.Active);
        after.Statistics.Single(stat => stat.Id == "athletics").Value
            .Should().Be(before.Statistics.Single(stat => stat.Id == "athletics").Value);
        after.Statistics.Single(stat => stat.Id == "athletics").Sources.Should().HaveCount(3);
        after.ToolProficiencies.Single(proficiency => proficiency.ElementId == _dice).Sources.Should().HaveCount(2);

        var restored = new Ruleset().DeserializePersistedComposition(
            System.Text.Json.JsonSerializer.Serialize((CharacterComposition)composition));
        rules.View(restored).Selections.Single(selection => selection.Id == training.Id).Answers
            .Should().Equal(athletics, perception, _dice);
        restored = rules.RecordChoice(restored, $"{_root}/species", []);
        rules.View(restored).RetainedAnswers.Where(answer => answer.DecisionId == training.Id)
            .Should().OnlyContain(answer => answer.State == Starlights.Modules.Characters.Domain.Building.AnswerState.Dormant);
        rules.View(restored).ToolProficiencies.Single(proficiency => proficiency.ElementId == _dice).Sources.Should().ContainSingle();
        restored = rules.RecordChoice(restored, $"{_root}/species", [human]);
        rules.View(restored).Selections.Single(selection => selection.Id == training.Id).Answers
            .Should().Equal(athletics, perception, _dice);
    }

    [TestMethod]
    public void RepeatableTrainingFeatKeepsSeparateChoicesAndNonStackingSources()
    {
        const string human = "srd521:species:human";
        const string skilled = "synthetic:origin-feat:skilled";
        const string athletics = "srd521:skill:athletics";
        const string perception = "srd521:skill:perception";
        var root = Fixture("1.1.0", marker: true);
        Element(root, human)["rules"]!.AsArray()
            .Select(node => node!.AsObject()).Single(rule => rule["id"]!.GetValue<string>() == "versatile")
            ["options"]!["ids"]!.AsArray().Add(skilled);
        Element(root, _soldier)["rules"]!.AsArray().Add(new JsonObject
        {
            ["id"] = "synthetic-training", ["kind"] = "grant", ["target"] = skilled
        });
        root["elements"]!.AsArray().Add(JsonNode.Parse("""
            {"id":"synthetic:origin-feat:skilled","name":"Synthetic Skilled","type":"origin-feat",
             "ruleset":"DND5E5","source":"source:srd-5.2.1","rules":[],
             "properties":[{"kind":"feat-definition","category":"origin","repeatability":{"kind":"repeatable"},
             "prerequisite":{"kind":"none"},"effects":[
             {"kind":"proficiency-choice","id":"training","count":3,"types":["skill","tool"]}]}]}
            """));
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", _root);
        var pack = Interpret(root);
        var rules = new BuildRules(pack, binding);
        var composition = rules.RecordChoice(rules.Initialize(binding), $"{_root}/background", [_soldier]);
        composition = rules.RecordChoice(composition, $"{_root}/background/{_soldier}/gaming-set", [_dice]);
        composition = rules.RecordChoice(composition, $"{_root}/class", ["srd521:class:fighter"]);
        composition = rules.RecordChoice(composition, $"{_root}/species", [human]);
        composition = rules.RecordChoice(composition, $"{_root}/species/{human}/versatile", [skilled]);
        var selections = rules.View(composition).Selections
            .Where(selection => selection.Id.StartsWith("dnd5e5-p1.", StringComparison.Ordinal)).ToArray();
        selections.Should().HaveCount(2);
        selections.Select(selection => selection.Id).Should().OnlyHaveUniqueItems();
        foreach (var selection in selections)
        {
            composition = rules.RecordChoice(composition, selection.Id, [athletics, perception, _dice]);
        }

        var view = rules.View(composition);
        view.ToolProficiencies.Single(proficiency => proficiency.ElementId == _dice).Sources.Should().HaveCount(3);
        view.Statistics.Single(stat => stat.Id == athletics["srd521:skill:".Length..]).Sources.Should().HaveCount(4);
        view.Selections.Where(selection => selections.Select(item => item.Id).Contains(selection.Id, StringComparer.Ordinal))
            .SelectMany(selection => selection.AnswerStatuses)
            .Should().OnlyContain(answer => answer.State == Starlights.Modules.Characters.Domain.Building.AnswerState.Active);
        rules.EvaluateToolCheck(composition, _dice, "srd521:ability:strength", athletics).Bonus.Should().BeNull();
        var lifecycle = new FighterAdvancementLifecycle(pack,
            pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!);
        var advancement = lifecycle.StartFighter(FighterAdvancementFacts.EmptySuccessor,
            Guid.Parse("11111111-1111-4111-8111-111111111111"), $"{_root}/class", 2);
        composition = WithAdvancement(composition, advancement);
        var toolCheck = rules.EvaluateToolCheck(composition, _dice, "srd521:ability:strength", athletics);
        toolCheck.Bonus.Should().Be(view.Abilities.Single(ability => ability.Id == "strength").Modifier + 2);
        toolCheck.ToolProficient.Should().BeTrue();
        toolCheck.SkillProficient.Should().BeTrue();
        toolCheck.HasAdvantage.Should().BeTrue();
        toolCheck.ProficiencySources.Should().HaveCount(6);
        var toolOnly = rules.EvaluateToolCheck(composition, _dice, "srd521:ability:strength");
        toolOnly.Bonus.Should().Be(toolCheck.Bonus);
        toolOnly.HasAdvantage.Should().BeFalse();
        advancement = lifecycle.SetFighterLevel(advancement, advancement.Entries[0].EntryId, 2,
            [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed)], 2);
        rules.EvaluateToolCheck(WithAdvancement(composition, advancement), _dice, "srd521:ability:strength", athletics)
            .Bonus.Should().BeNull();
    }

    [TestMethod]
    public void MarkerIsStrictAndSuccessorOnly()
    {
        var valid = Fixture("1.1.0", marker: true);
        Interpret(valid).Elements[_dice].Property<ToolProficiencyProperty>().Should().NotBeNull();
        Action legacy = () => Interpret(Fixture("1.0.0", marker: true));
        legacy.Should().Throw<InvalidOperationException>();

        var invalidField = Fixture("1.1.0", marker: true);
        Element(invalidField, _dice)["properties"]![0]!["extra"] = true;
        Action unknown = () => Interpret(invalidField);
        unknown.Should().Throw<InvalidOperationException>();
        var duplicate = valid.ToJsonString().Replace("\"kind\":\"tool-proficiency\"",
            "\"kind\":\"tool-proficiency\",\"kind\":\"tool-proficiency\"", StringComparison.Ordinal);
        Action duplicatedField = () => Interpret(duplicate);
        duplicatedField.Should().Throw<JsonException>();

        var invalidType = Fixture("1.1.0", marker: true);
        Element(invalidType, _dice)["type"] = "skill";
        Action wrongType = () => Interpret(invalidType);
        wrongType.Should().Throw<InvalidOperationException>();

        var invalidRules = Fixture("1.1.0", marker: true);
        Element(invalidRules, _dice)["rules"]!.AsArray().Add(new JsonObject
        {
            ["id"] = "duplicate", ["kind"] = "statistic",
            ["target"] = new JsonObject { ["subject"] = "character", ["statistic"] = "initiative" },
            ["operation"] = "increase", ["value"] = 1
        });
        Action executableRules = () => Interpret(invalidRules);
        executableRules.Should().Throw<InvalidOperationException>();
    }

    private static JsonObject Fixture(string version, bool marker)
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05.json")!;
        using var reader = new StreamReader(stream);
        var root = JsonNode.Parse(reader.ReadToEnd())!.AsObject();
        root["version"] = version;
        if (marker)
        {
            Element(root, _dice)["properties"] = new JsonArray(new JsonObject { ["kind"] = "tool-proficiency" });
        }

        return root;
    }

    private static JsonObject Element(JsonObject root, string id)
    {
        return root["elements"]!.AsArray().Select(node => node!.AsObject())
            .Single(element => element["id"]!.GetValue<string>() == id);
    }

    private static ContentPack Interpret(JsonObject root)
    {
        return Interpret(root.ToJsonString());
    }

    private static CharacterComposition WithAdvancement(ICharacterComposition composition, FighterAdvancementFacts advancement)
    {
        var dnd = (CharacterComposition)composition;
        var facts = BuildRules.Facts(dnd);
        return new(dnd.Build, new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, advancement));
    }

    private static ContentPack Interpret(string json)
    {
        var reader = new ContentPackReader(new RulesetContentRegistry([new ContentPackInterpreter()]));
        return new ContentPackInterpreter().Interpret(reader.Read(json));
    }
}

using System.Text.Json.Nodes;
using System.Text.Json;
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
    private const string Root = "srd521:character:default";
    private const string Soldier = "srd521:background:soldier";
    private const string Dice = "srd521:gaming-set:dice";

    [TestMethod]
    public void SoldierChoiceProjectsTypedGrantAndPreservesBothNonStackingSources()
    {
        var root = Fixture("1.1.0", marker: true);
        Element(root, Root)["rules"]!.AsArray().Add(new JsonObject
        {
            ["id"] = "synthetic-dice-grant", ["kind"] = "grant", ["target"] = Dice
        });
        var pack = Interpret(root);
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", Root);
        var rules = new BuildRules(pack, binding);
        var composition = rules.Initialize(binding);
        composition = rules.RecordChoice(composition, $"{Root}/background", [Soldier]);
        var choice = $"{Root}/background/{Soldier}/gaming-set";
        rules.View(composition).Selections.Single(selection => selection.Id == choice)
            .Options.Select(option => option.Id).Should().Contain(Dice);
        composition = rules.RecordChoice(composition, choice, [Dice]);

        var view = rules.View(composition);
        var proficiency = view.ToolProficiencies.Should().ContainSingle().Subject;
        proficiency.ElementId.Should().Be(Dice);
        proficiency.Sources.Should().BeEquivalentTo(
            $"{Root}/synthetic-dice-grant", $"{choice}/{Dice}");
        view.Entries.Count(entry => entry.Name == "Dice proficiency").Should().Be(1);
    }

    [TestMethod]
    public void DisplayReminderAloneIsNotATypedProficiency()
    {
        var root = Fixture("1.1.0", marker: false);
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", Root);
        var rules = new BuildRules(Interpret(root), binding);
        var composition = rules.RecordChoice(rules.Initialize(binding), $"{Root}/background", [Soldier]);
        composition = rules.RecordChoice(composition, $"{Root}/background/{Soldier}/gaming-set", [Dice]);
        rules.View(composition).ToolProficiencies.Should().BeEmpty();
    }

    [TestMethod]
    public void MarkerIsStrictAndSuccessorOnly()
    {
        var valid = Fixture("1.1.0", marker: true);
        Interpret(valid).Elements[Dice].Property<ToolProficiencyProperty>().Should().NotBeNull();
        Action legacy = () => Interpret(Fixture("1.0.0", marker: true));
        legacy.Should().Throw<InvalidOperationException>();

        var invalidField = Fixture("1.1.0", marker: true);
        Element(invalidField, Dice)["properties"]![0]!["extra"] = true;
        Action unknown = () => Interpret(invalidField);
        unknown.Should().Throw<InvalidOperationException>();
        var duplicate = valid.ToJsonString().Replace("\"kind\":\"tool-proficiency\"",
            "\"kind\":\"tool-proficiency\",\"kind\":\"tool-proficiency\"", StringComparison.Ordinal);
        Action duplicatedField = () => Interpret(duplicate);
        duplicatedField.Should().Throw<JsonException>();

        var invalidType = Fixture("1.1.0", marker: true);
        Element(invalidType, Dice)["type"] = "skill";
        Action wrongType = () => Interpret(invalidType);
        wrongType.Should().Throw<InvalidOperationException>();

        var invalidRules = Fixture("1.1.0", marker: true);
        Element(invalidRules, Dice)["rules"]!.AsArray().Add(new JsonObject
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
            Element(root, Dice)["properties"] = new JsonArray(new JsonObject { ["kind"] = "tool-proficiency" });
        }

        return root;
    }

    private static JsonObject Element(JsonObject root, string id) =>
        root["elements"]!.AsArray().Select(node => node!.AsObject())
            .Single(element => element["id"]!.GetValue<string>() == id);

    private static ContentPack Interpret(JsonObject root) => Interpret(root.ToJsonString());

    private static ContentPack Interpret(string json)
    {
        var reader = new ContentPackReader(new RulesetContentRegistry([new ContentPackInterpreter()]));
        return new ContentPackInterpreter().Interpret(reader.Read(json));
    }
}

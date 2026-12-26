using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class ArmorAuthorityTests
{
    [TestMethod]
    [DataRow("unarmored", 12)]
    [DataRow("worn", 17)]
    [DataRow("worn-light", 15)]
    [DataRow("worn-light-unresolved", null)]
    [DataRow("removed", null)]
    [DataRow("non-owned", null)]
    [DataRow("unknown-element", null)]
    [DataRow("not-armor", null)]
    [DataRow("zero-quantity", null)]
    [DataRow("negative-quantity", null)]
    [DataRow("duplicate", null)]
    public void GenericContributionRequiresUniqueCurrentOwnedArmor(string scenario, int? expected)
    {
        // arrange - no legacy content, IDs or feat special cases.
        var interpreter = new ContentPackInterpreter();
        var document = """
            {"format":"starlights-content/1","id":"armor-fixture","name":"Armor fixture","version":"1.0.0",
             "licence":"CC0","attribution":"Synthetic test","sources":[{"id":"test","name":"Test"}],"elements":[
             {"id":"root","name":"Root","type":"character","ruleset":"DND5E5","source":"test",
              "properties":[{"kind":"standard-array","values":[14,15,13,12,10,8]}],"rules":[
              {"id":"dex","kind":"grant","target":"dex"},
              {"id":"a","kind":"grant","target":"a"},{"id":"b","kind":"grant","target":"b"},
              {"id":"c","kind":"grant","target":"c"},{"id":"d","kind":"grant","target":"d"},
              {"id":"e","kind":"grant","target":"e"},
              {"id":"defense","kind":"statistic","target":{"subject":"character","statistic":"armor-class"},"operation":"increase","value":1,
               "requirement":{"subject":"character","fact":"wearing-armor","is":true}}]},
             {"id":"dex","name":"Dexterity","type":"ability","ruleset":"DND5E5","source":"test",
              "ability":{"prefix":"dexterity","modifier":"floor((dexterity.score - 10) / 2)"},"rules":[]},
             {"id":"a","name":"A","type":"ability","ruleset":"DND5E5","source":"test","ability":{"prefix":"a","modifier":"0"},"rules":[]},
             {"id":"b","name":"B","type":"ability","ruleset":"DND5E5","source":"test","ability":{"prefix":"b","modifier":"0"},"rules":[]},
             {"id":"c","name":"C","type":"ability","ruleset":"DND5E5","source":"test","ability":{"prefix":"c","modifier":"0"},"rules":[]},
             {"id":"d","name":"D","type":"ability","ruleset":"DND5E5","source":"test","ability":{"prefix":"d","modifier":"0"},"rules":[]},
             {"id":"e","name":"E","type":"ability","ruleset":"DND5E5","source":"test","ability":{"prefix":"e","modifier":"0"},"rules":[]},
             {"id":"armor","name":"Armor","type":"item","ruleset":"DND5E5","source":"test",
              "properties":[{"kind":"armor","armorClass":16}],"rules":[]},
             {"id":"other","name":"Other","type":"item","ruleset":"DND5E5","source":"test","rules":[]}]}
            """;
        if (scenario.StartsWith("worn-light", StringComparison.Ordinal))
        {
            document = document.Replace(
                """{"kind":"armor","armorClass":16}""",
                """{"kind":"armor","armorClass":12,"dexterity":"full"}""", StringComparison.Ordinal);
        }
        if (scenario == "worn-light-unresolved")
        {
            document = document.Replace("floor((dexterity.score - 10) / 2)", "floor((dexterity.score - 10) / 0)", StringComparison.Ordinal);
        }
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(document));
        var binding = new CharacterContentBinding(pack.PackId, pack.Version, "root");
        var rules = new BuildRules(pack, binding);
        var initial = (CharacterComposition)rules.Initialize(binding);
        var original = BuildRules.Facts(initial);
        var item = new OwnedItem("owned", scenario switch
        {
            "unknown-element" => "missing",
            "not-armor" => "other",
            _ => "armor"
        }, scenario switch { "zero-quantity" => 0, "negative-quantity" => -1, _ => 1 });
        EquipmentReceipt[] receipts = scenario == "removed" ? []
            : [new("package", "option", 0, scenario == "duplicate" ? [item, item] : [item])];
        var armorId = scenario == "unarmored" ? null : scenario == "non-owned" ? "someone-elses-item" : item.Id;
        var facts = new BuildFacts(original.Choices, original.Inputs, receipts, armorId, null,
            original.AbilityGeneration, original.OptionOverrides, original.SourceIds);
        var composition = new CharacterComposition(initial.Build, facts);

        if (item.Quantity < 1)
        {
            ArmorEquipmentAuthority.Resolve(pack, receipts, armorId).Should().BeNull();
            // Persisted malformed quantities are already rejected before projection.
            Action invalid = () => rules.View(composition);
            invalid.Should().Throw<InvalidSavedBuildCompositionException>();
            return;
        }

        // act - use the real calculation and readiness projection, not a local AC calculator.
        var view = rules.View(composition);
        var armorClass = view.Statistics.Single(statistic => statistic.Id == "armor-class");

        // assert
        armorClass.Value.Should().Be(expected);
        armorClass.Sources.Contains("root/defense").Should().Be(scenario.StartsWith("worn", StringComparison.Ordinal));
        if (expected is null)
        {
            armorClass.Sources.Should().NotContain("unarmored");
            armorClass.CalculationIssues.Should().Contain(issue => issue.Code == "calculation.unresolved"
                && issue.Subject.Id == "armor-class");
            view.ReadinessIssues.Should().Contain(issue => issue.Code == "calculation.unresolved"
                && issue.Subject.Id == "armor-class");
            view.SheetReady.Should().BeFalse();
            if (scenario != "worn-light-unresolved")
            {
                Action equip = () => rules.Equip(composition, armorId, null);
                equip.Should().Throw<ArgumentException>();
            }
        }
        else
        {
            armorClass.CalculationIssues.Should().BeEmpty();
            rules.Equip(composition, armorId, null).Should().NotBeNull();
        }
    }

    [TestMethod]
    [DataRow("""{"kind":"armor","armorClass":12,"dexterity":null}""")]
    [DataRow("""{"kind":"armor","armorClass":12,"dexterity":"none"}""")]
    [DataRow("""{"kind":"armor","armorClass":12,"dexterity":"full","extra":1}""")]
    [DataRow("""{"kind":"armor","armorClass":12,"dexterity":"full","dexterity":"full"}""")]
    [DataRow("""{"kind":"armor","armorClass":0,"dexterity":"full"}""")]
    [DataRow("""{"kind":"armor","armorClass":31,"dexterity":"full"}""")]
    [DataRow("""{"kind":"armor","armorClass":12.5,"dexterity":"full"}""")]
    public void InvalidArmorDeclarationsFailClosed(string declaration)
    {
    var interpreter = new ContentPackInterpreter();
    var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
    var document = """
        {"format":"starlights-content/1","id":"armor-fixture","name":"Armor fixture","version":"1.0.0",
         "licence":"CC0","attribution":"Synthetic test","sources":[{"id":"test","name":"Test"}],"elements":[
         {"id":"armor","name":"Armor","type":"item","ruleset":"DND5E5","source":"test",
          "properties":[ARMOR],"rules":[]}]}
        """.Replace("ARMOR", declaration, StringComparison.Ordinal);
    Action interpret = () => interpreter.Interpret(reader.Read(document));
    if (declaration.Contains("\"dexterity\":\"full\",\"dexterity\":", StringComparison.Ordinal))
        {
        interpret.Should().Throw<System.Text.Json.JsonException>();
    }
    else
    {
            interpret.Should().Throw<InvalidOperationException>();
    }
    }
}

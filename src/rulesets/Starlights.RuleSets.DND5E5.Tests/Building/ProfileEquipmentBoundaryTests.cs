using AwesomeAssertions;
using System.Text.Json.Nodes;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Tests.Building;

[TestClass]
public sealed class ProfileEquipmentBoundaryTests
{
    [TestMethod]
    public void ProfileCannotBeNewlyAllocatedOrChangedOutsideAllocationAuthority()
    {
        var document = Document();
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        var binding = new CharacterContentBinding(pack.PackId, pack.Version, "srd521:character:authored-fighter");
        var build = new BuildRules(pack, binding);
        var initial = (CharacterComposition)build.Initialize(binding);
        var original = BuildRules.Facts(initial);
        var receipts = new[]
        {
            new EquipmentReceipt("package", "srd521:fighter-package:a", 0,
                [new OwnedItem("sword", "srd521:item:greatsword", 1),
                 new OwnedItem("flail", "srd521:item:flail", 1),
                 new OwnedItem("armor", "srd521:item:chain-mail", 1)])
        };
        CharacterComposition WithWeapon(string? weapon)
        {
            return new(initial.Build,
                new BuildFacts(original.Choices, original.Inputs, receipts, null, weapon,
                    original.AbilityGeneration, original.OptionOverrides, original.SourceIds));
        }

        Action allocate = () => build.Equip(WithWeapon(null), null, "sword");
        allocate.Should().Throw<CharacterDependencyUnavailableException>();
        Action replace = () => build.Equip(WithWeapon("sword"), null, "flail");
        replace.Should().Throw<CharacterDependencyUnavailableException>();
        var retained = build.Equip(WithWeapon("sword"), "armor", "sword");
        BuildRules.Facts(retained).WeaponId.Should().Be("sword");
        BuildRules.Facts(retained).ArmorId.Should().Be("armor");
        var view = build.View(retained);
        view.Attacks.Should().BeEmpty();
        view.SheetReady.Should().BeFalse();
        Action clear = () => build.Equip(retained, "armor", null);
        clear.Should().Throw<CharacterDependencyUnavailableException>();
    }

    [TestMethod]
    [DataRow("wrong-type")]
    [DataRow("duplicate")]
    [DataRow("mixed")]
    [DataRow("ability")]
    [DataRow("missing-ammunition")]
    [DataRow("wrong-ammunition")]
    public void NonF05ProfileStillRejectsInvalidDeclarations(string scenario)
    {
        var document = Document();
        var elements = document["elements"]!.AsArray();
        var sword = elements.Single(item => item!["id"]!.GetValue<string>() == "srd521:item:greatsword")!;
        var longbow = elements.Single(item => item!["id"]!.GetValue<string>() == "srd521:item:longbow")!;
        switch (scenario)
        {
            case "wrong-type": sword["type"] = "feature"; break;
            case "duplicate": sword["properties"]!.AsArray().Add(sword["properties"]![0]!.DeepClone()); break;
            case "mixed": sword["properties"]!.AsArray().Add(JsonNode.Parse("""
                {"kind":"weapon","ability":"strength","damage":"2d6","damageType":"slashing","mastery":"Graze"}
                """)); break;
            case "ability":
                sword["properties"]!.AsArray().Single(property =>
                    property!["kind"]!.GetValue<string>() == "weapon-v2")!["uses"]![0]!["abilities"]![0] = "unknown";
                break;
            case "missing-ammunition":
                longbow["properties"]!.AsArray().Single(property =>
                    property!["kind"]!.GetValue<string>() == "weapon-v2")!["uses"]![0]!["ammunitionItemId"] = "missing";
                break;
            case "wrong-ammunition":
                elements.Single(item => item!["id"]!.GetValue<string>() == "srd521:item:arrows")!
                    ["properties"]!.AsArray().Clear();
                break;
        }
        var interpreter = new ContentPackInterpreter();
        Action interpret = () => interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(document.ToJsonString()));
        interpret.Should().Throw<InvalidOperationException>();
    }

    private static JsonNode Document()
    {
        using var stream = typeof(ContentPack).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json");
        using var reader = new StreamReader(stream!);
        var document = JsonNode.Parse(reader.ReadToEnd())!;
        var fighter = document["elements"]!.AsArray()
            .Single(item => item!["id"]!.GetValue<string>() == "srd521:class:fighter")!;
        var rules = fighter["rules"]!.AsArray();
        rules.Remove(rules.Single(rule => rule!["id"]!.GetValue<string>() == "weapon-masteries"));
        return document;
    }
}

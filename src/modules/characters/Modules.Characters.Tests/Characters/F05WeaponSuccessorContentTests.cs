using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class F05WeaponSuccessorContentTests
{
    private const string _directoryPath = "src/rulesets/Starlights.RuleSets.DND5E5/Content";
    private const string _fileName = "srd-5.2.1-f05-1.2.0.json";
    private const string _digest = "565BA5627FAA8B1F107E82B9882A230DE18AE9031BCAFBD65C03EBF667F82E04";

    [TestMethod]
    public void StrictReaderAndInterpreterLoadFrozenSourceWithAllFiveExactProfiles()
    {
        var bytes = File.ReadAllBytes(PathFor(_fileName));
        Convert.ToHexString(SHA256.HashData(bytes)).Should().Be(_digest);
        var pack = Interpret(bytes);
        pack.RawPackSha256.Should().Be(_digest);
        pack.PackId.Should().Be("srd-5.2.1-f05");
        pack.Version.Should().Be("1.2.0");
        pack.Elements.Values.Count(element => element.Property<WeaponProfileProperty>() is not null).Should().Be(5);

        var greatsword = Profile(pack, "greatsword");
        (greatsword.Classification, greatsword.TrainingCategory, greatsword.Mastery)
            .Should().Be(("melee", "martial", "Graze"));
        greatsword.Traits.Should().Equal("heavy", "two-handed");
        AssertUse(greatsword.Uses.Single(), "melee", "melee", "melee", "strength", "2d6", "slashing", 2, 5, null, null);
        var flail = Profile(pack, "flail");
        (flail.Classification, flail.TrainingCategory, flail.Mastery).Should().Be(("melee", "martial", "Sap"));
        flail.Traits.Should().BeEmpty();
        AssertUse(flail.Uses.Single(), "melee", "melee", "melee", "strength", "1d8", "bludgeoning", 1, 5, null, null);
        var javelin = Profile(pack, "javelin");
        (javelin.Classification, javelin.TrainingCategory, javelin.Mastery).Should().Be(("melee", "simple", "Slow"));
        javelin.Traits.Should().Equal("thrown");
        javelin.Uses.Should().HaveCount(2);
        AssertUse(javelin.Uses.Single(use => use.Id == "melee"), "melee", "melee", "melee", "strength", "1d6", "piercing", 1, 5, null, null);
        AssertUse(javelin.Uses.Single(use => use.Id == "thrown"), "thrown", "ranged", "thrown", "strength", "1d6", "piercing", 1, null, 30, 120);
        var spear = Profile(pack, "spear");
        (spear.Classification, spear.TrainingCategory, spear.Mastery).Should().Be(("melee", "simple", "Sap"));
        spear.Traits.Should().Equal("thrown", "versatile");
        spear.Uses.Should().HaveCount(3);
        AssertUse(spear.Uses.Single(use => use.Id == "melee-one"), "melee-one", "melee", "melee", "strength", "1d6", "piercing", 1, 5, null, null);
        AssertUse(spear.Uses.Single(use => use.Id == "melee-two"), "melee-two", "melee", "melee", "strength", "1d8", "piercing", 2, 5, null, null);
        AssertUse(spear.Uses.Single(use => use.Id == "thrown"), "thrown", "ranged", "thrown", "strength", "1d6", "piercing", 1, null, 20, 60);
        var bow = Profile(pack, "shortbow");
        (bow.Classification, bow.TrainingCategory, bow.Mastery).Should().Be(("ranged", "simple", "Vex"));
        bow.Traits.Should().Equal("ammunition", "two-handed");
        AssertUse(bow.Uses.Single(), "ranged", "ranged", "ammunition", "dexterity", "1d6", "piercing", 2, null, 80, 320);
        bow.Uses.Single().AmmunitionItemId.Should().Be("srd521:item:arrows");
        pack.Elements["srd521:item:arrows"].Property<AmmunitionProperty>().Should().NotBeNull();
        pack.Elements["srd521:species:human"].Property<HandPositionsProperty>()!.Positions
            .Select(position => (position.Id, position.Label)).Should().Equal(("left", "Left hand"), ("right", "Right hand"));
        pack.Elements["srd521:mastery:spear"].Property<WeaponMasteryProperty>()!.WeaponId.Should().Be("srd521:item:spear");
        pack.Elements["srd521:mastery:shortbow"].Property<WeaponMasteryProperty>()!.WeaponId.Should().Be("srd521:item:shortbow");
    }

    [TestMethod]
    public void PreservesPriorBytesAndStableElementAndRuleIds()
    {
        var old = File.ReadAllBytes(PathFor("srd-5.2.1-f05.json"));
        var prior = File.ReadAllBytes(PathFor("srd-5.2.1-f05-1.1.0.json"));
        Convert.ToHexString(SHA256.HashData(old)).Should().Be("0739FCA0A30F7D2051252E102D0EEFE786D4A1E15920F5AA56E647CACC7F380D");
        Convert.ToHexString(SHA256.HashData(prior)).Should().Be("F71B71F81E55BE47B72C326DC2AFC2176563427EF26507E91A5E1F91418FD1A4");
        Interpret(old).Version.Should().Be("1.0.0");
        Interpret(prior).Version.Should().Be("1.1.0");
        var previous = JsonNode.Parse(prior)!["elements"]!.AsArray();
        var successor = JsonNode.Parse(File.ReadAllBytes(PathFor(_fileName)))!["elements"]!.AsArray()
            .ToDictionary(element => element!["id"]!.GetValue<string>(), element => element!);
        var changed = new HashSet<string>(StringComparer.Ordinal)
        {
            "srd521:species:human", "srd521:item:greatsword", "srd521:item:flail", "srd521:item:javelin",
            "srd521:item:spear", "srd521:item:shortbow", "srd521:item:arrows"
        };
        foreach (var element in previous)
        {
            var id = element!["id"]!.GetValue<string>();
            successor.Should().ContainKey(id);
            var rules = successor[id]["rules"]!.AsArray().Select(rule => rule!["id"]!.GetValue<string>()).ToArray();
            foreach (var rule in element["rules"]!.AsArray())
            {
                rules.Should().Contain(rule!["id"]!.GetValue<string>());
            }
            if (!changed.Contains(id))
            {
                JsonNode.DeepEquals(element, successor[id]).Should().BeTrue(id);
            }
        }

        JsonNode.DeepEquals(previous.Single(element => element!["id"]!.GetValue<string>() == "srd521:soldier-package:a"),
            successor["srd521:soldier-package:a"]).Should().BeTrue();
        JsonNode.DeepEquals(previous.Single(element => element!["id"]!.GetValue<string>() == "srd521:fighter-package:a"),
            successor["srd521:fighter-package:a"]).Should().BeTrue();
    }

    [TestMethod]
    public void SyntheticRangedThrownDartIsNotConfusedWithThrownMeleeJavelin()
    {
        const string dart = """
            {"kind":"weapon-v2","classification":"ranged","trainingCategory":"simple","mastery":"Vex","traits":["finesse","thrown"],
             "uses":[{"id":"thrown","label":"Thrown","mode":"ranged","delivery":"thrown",
             "abilities":["strength","dexterity"],"damage":"1d4","damageType":"piercing","hands":1,
             "rangeFeet":{"normal":20,"long":60}}]}
            """;
        using var document = JsonDocument.Parse(dart);
        var parsed = WeaponProfileProperty.Parse(document.RootElement);
        parsed.Classification.Should().Be("ranged");
        parsed.Traits.Should().Equal("finesse", "thrown");
        parsed.Uses.Single().Delivery.Should().Be("thrown");
        parsed.Uses.Single().Abilities.Should().Equal("strength", "dexterity");
        Profile(Interpret(File.ReadAllBytes(PathFor(_fileName))), "javelin").Classification.Should().Be("melee");
        var renamed = JsonNode.Parse(File.ReadAllText(PathFor(_fileName)))!.AsObject();
        Item(renamed, "srd521:item:javelin")["name"] = "Misleading ranged label";
        Profile(Interpret(Encoding.UTF8.GetBytes(renamed.ToJsonString())), "javelin").Classification.Should().Be("melee");
    }

    [TestMethod]
    public void StrictProfileAndHandParsersRejectMalformedDeclarations()
    {
        const string valid = """
            {"kind":"weapon-v2","classification":"ranged","trainingCategory":"simple","mastery":"Vex","traits":["ammunition","two-handed"],
             "uses":[{"id":"ranged","label":"Ranged","mode":"ranged","delivery":"ammunition",
             "abilities":["dexterity"],"damage":"1d6","damageType":"piercing","hands":2,
             "rangeFeet":{"normal":80,"long":320},"ammunitionItemId":"srd521:item:arrows"}]}
            """;
        string[] invalid =
        [
            valid.Replace("\"classification\":\"ranged\"", "\"classification\":\"unknown\"", StringComparison.Ordinal),
            valid.Replace("\"classification\":\"ranged\"", "\"classification\":\"ranged\",\"classification\":\"ranged\"", StringComparison.Ordinal),
            valid.Replace("\"trainingCategory\":\"simple\"", "\"trainingCategory\":null", StringComparison.Ordinal),
            valid.Replace("\"trainingCategory\":\"simple\"", "\"trainingCategory\":\"exotic\"", StringComparison.Ordinal),
            valid.Replace("\"mastery\":\"Vex\"", "\"mastery\":\"other\"", StringComparison.Ordinal),
            valid.Replace("\"traits\":[\"ammunition\",\"two-handed\"]", "\"traits\":[\"ammunition\",\"ammunition\"]", StringComparison.Ordinal),
            valid.Replace("\"traits\":[\"ammunition\",\"two-handed\"]", "\"traits\":[\"ammunition\",\"unknown\"]", StringComparison.Ordinal),
            valid.Replace("\"traits\":[\"ammunition\",\"two-handed\"]", "\"traits\":[\"two-handed\"]", StringComparison.Ordinal),
            valid.Replace("\"traits\":[\"ammunition\",\"two-handed\"]", "\"traits\":[\"ammunition\"]", StringComparison.Ordinal),
            valid.Replace("\"traits\":[\"ammunition\",\"two-handed\"]", "\"traits\":[\"ammunition\",\"two-handed\",\"finesse\"]", StringComparison.Ordinal),
            valid.Replace("\"hands\":2", "\"hands\":0", StringComparison.Ordinal),
            valid.Replace("\"hands\":2", "\"hands\":3", StringComparison.Ordinal),
            valid.Replace("\"hands\":2", "\"hands\":2,\"extra\":true", StringComparison.Ordinal),
            valid.Replace("\"id\":\"ranged\"", "\"id\":\"ranged\\n\"", StringComparison.Ordinal),
            valid.Replace("\"damage\":\"1d6\"", "\"damage\":\"2d7\"", StringComparison.Ordinal),
            valid.Replace("\"damageType\":\"piercing\"", "\"damageType\":\"fire\"", StringComparison.Ordinal),
            valid.Replace("\"abilities\":[\"dexterity\"]", "\"abilities\":[\"dexterity\",\"dexterity\"]", StringComparison.Ordinal),
            valid.Replace("\"abilities\":[\"dexterity\"]", "\"abilities\":[]", StringComparison.Ordinal),
            valid.Replace("\"abilities\":[\"dexterity\"]", "\"abilities\":[\"intelligence\"]", StringComparison.Ordinal),
            valid.Replace("\"mode\":\"ranged\"", "\"mode\":\"melee\"", StringComparison.Ordinal),
            valid.Replace("\"delivery\":\"ammunition\"", "\"delivery\":\"thrown\"", StringComparison.Ordinal),
            valid.Replace("\"long\":320", "\"long\":79", StringComparison.Ordinal),
            valid.Replace("\"normal\":80", "\"normal\":0", StringComparison.Ordinal),
            valid.Replace(",\"ammunitionItemId\":\"srd521:item:arrows\"", "", StringComparison.Ordinal),
            valid.Replace("\"ammunitionItemId\":\"srd521:item:arrows\"", "\"ammunitionItemId\":null", StringComparison.Ordinal),
            valid.Replace("\"rangeFeet\":{", "\"reachFeet\":5,\"rangeFeet\":{", StringComparison.Ordinal),
            valid.Replace("\"normal\":80", "\"normal\":80,\"normal\":80", StringComparison.Ordinal),
            valid.Replace("\"rangeFeet\":{", "\"rangeFeet\":{\"extra\":1,", StringComparison.Ordinal),
            valid.Replace("\"uses\":[{", "\"uses\":null,\"unused\":[{", StringComparison.Ordinal),
            valid.Replace("\"uses\":[", "\"uses\":[],\"unknown\":[", StringComparison.Ordinal)
        ];
        foreach (var json in invalid)
        {
            using var document = JsonDocument.Parse(json);
            Action parse = () => WeaponProfileProperty.Parse(document.RootElement);
            parse.Should().Throw<InvalidOperationException>(json);
        }

        const string hands = """
            {"kind":"hand-positions","policy":"reference-human","positions":[
             {"id":"left","label":"Left","uses":["wield"]},{"id":"right","label":"Right","uses":["wield"]}]}
            """;
        string[] invalidHands =
        [
            hands.Replace("\"id\":\"right\"", "\"id\":\"left\"", StringComparison.Ordinal),
            hands.Replace("\"policy\":\"reference-human\"", "\"policy\":\"srd\"", StringComparison.Ordinal),
            hands.Replace("\"policy\":\"reference-human\"", "\"policy\":null", StringComparison.Ordinal),
            hands.Replace("\"uses\":[\"wield\"]", "\"uses\":[]", StringComparison.Ordinal),
            hands.Replace("\"label\":\"Right\"", "\"label\":\"Right\",\"unknown\":true", StringComparison.Ordinal),
            hands.Replace("\"id\":\"left\"", "\"id\":\"left\",\"id\":\"left\"", StringComparison.Ordinal)
        ];
        foreach (var json in invalidHands)
        {
            using var handDocument = JsonDocument.Parse(json);
            Action parseHands = () => HandPositionsProperty.Parse(handDocument.RootElement);
            parseHands.Should().Throw<InvalidOperationException>();
        }
    }

    [TestMethod]
    public void WholePackRejectsMissingProfilesUsesHandPolicyAndBadAmmunitionReferences()
    {
        var original = File.ReadAllText(PathFor(_fileName));
        Action<JsonObject>[] mutations =
        [
            root => Item(root, "srd521:item:spear").Remove("properties"),
            root => Item(root, "srd521:species:human").Remove("properties"),
            root => Item(root, "srd521:item:arrows").Remove("properties"),
            root => root["elements"]!.AsArray().Remove(Item(root, "srd521:mastery:spear")),
            root => Item(root, "srd521:item:shortbow")["properties"]![0]!["uses"]![0]!["ammunitionItemId"] = "srd521:item:flail",
            root => Item(root, "srd521:item:shortbow")["properties"]![0]!["uses"]![0]!["ammunitionItemId"] = "missing:item",
            root => Item(root, "srd521:item:javelin")["properties"]![0]!["uses"]!.AsArray().RemoveAt(1),
            root => Item(root, "srd521:item:greatsword")["properties"]![0]!["uses"]![0]!["hands"] = 1,
            root => Item(root, "srd521:item:shortbow")["properties"]![0]!["uses"]![0]!["id"] = "thrown",
            root => Item(root, "srd521:item:spear")["properties"]![0]!["uses"]![0]!["abilities"] = new JsonArray("intelligence"),
            root => Item(root, "srd521:species:human")["properties"]![0]!["positions"]![1]!["id"] = "left",
            root => root["version"] = "1.1.0"
        ];
        foreach (var mutation in mutations)
        {
            var root = JsonNode.Parse(original)!.AsObject();
            mutation(root);
            Action interpret = () => Interpret(Encoding.UTF8.GetBytes(root.ToJsonString()));
            interpret.Should().Throw<InvalidOperationException>();
        }
    }

    private static void AssertUse(WeaponProfileProperty.Use use, string id, string mode, string delivery, string ability,
        string damage, string damageType, int hands, int? reach, int? normal, int? longRange)
    {
        (use.Id, use.Mode, use.Delivery, use.Damage, use.DamageType, use.Hands, use.ReachFeet)
            .Should().Be((id, mode, delivery, damage, damageType, hands, reach));
        use.Abilities.Should().Equal(ability);
        (use.RangeFeet?.Normal).Should().Be(normal);
        (use.RangeFeet?.Long).Should().Be(longRange);
    }

    private static WeaponProfileProperty Profile(ContentPack pack, string name)
    {
        return pack.Elements[$"srd521:item:{name}"].Property<WeaponProfileProperty>()!;
    }

    private static JsonObject Item(JsonObject root, string id)
    {
        return root["elements"]!.AsArray().Single(element => element!["id"]!.GetValue<string>() == id)!.AsObject();
    }

    private static ContentPack Interpret(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var interpreter = new ContentPackInterpreter();
        return interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
    }

    private static string PathFor(string file)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, _directoryPath, file);
            if (File.Exists(path))
            {
                return path;
            }
            directory = directory.Parent;
        }
        throw new FileNotFoundException("The assigned content resource was not found.", file);
    }
}

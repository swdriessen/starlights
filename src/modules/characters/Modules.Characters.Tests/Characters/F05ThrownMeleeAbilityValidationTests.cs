using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class F05ThrownMeleeAbilityValidationTests
{
    private const string _meleeThrown = """
        {"kind":"weapon-v2","classification":"melee","trainingCategory":"simple","mastery":"Slow","traits":["thrown"],
         "uses":[
           {"id":"melee","label":"Melee","mode":"melee","delivery":"melee","abilities":["strength"],
            "damage":"1d6","damageType":"piercing","hands":1,"reachFeet":5},
           {"id":"thrown","label":"Thrown","mode":"ranged","delivery":"thrown","abilities":["strength"],
            "damage":"1d6","damageType":"piercing","hands":1,"rangeFeet":{"normal":30,"long":120}}
         ]}
        """;

    [TestMethod]
    public void RejectsMismatchedThrownAbilitiesAndUnmappedMeleeAlternatives()
    {
        var mismatch = Fixture();
        Abilities(mismatch, 1, "dexterity");
        Action parseMismatch = () => Parse(mismatch);
        parseMismatch.Should().Throw<InvalidOperationException>();

        var reversed = Fixture();
        Abilities(reversed, 0, "dexterity");
        Action parseReversed = () => Parse(reversed);
        parseReversed.Should().Throw<InvalidOperationException>();

        var noMelee = Fixture();
        noMelee["uses"]!.AsArray().RemoveAt(0);
        Action parseNoMelee = () => Parse(noMelee);
        parseNoMelee.Should().Throw<InvalidOperationException>();

        var multipleMelee = Fixture();
        multipleMelee["traits"] = new JsonArray("thrown", "versatile");
        var alternative = multipleMelee["uses"]![0]!.DeepClone();
        alternative["id"] = "melee-two";
        alternative["hands"] = 2;
        alternative["abilities"] = new JsonArray("dexterity");
        multipleMelee["uses"]!.AsArray().Add(alternative);
        Action parseUnmappedAlternative = () => Parse(multipleMelee);
        parseUnmappedAlternative.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void AcceptsMatchingChoicesAndFinesseRegardlessOfDeclarationOrder()
    {
        var ordinary = Parse(Fixture());
        ordinary.Uses.Select(use => use.Abilities.Single()).Should().Equal("strength", "strength");

        var versatile = Fixture();
        versatile["traits"] = new JsonArray("thrown", "versatile");
        var twoHanded = versatile["uses"]![0]!.DeepClone();
        twoHanded["id"] = "melee-two";
        twoHanded["hands"] = 2;
        versatile["uses"]!.AsArray().Add(twoHanded);
        Parse(versatile).Uses.Should().HaveCount(3);

        var finesse = Fixture();
        finesse["traits"] = new JsonArray("finesse", "thrown");
        Abilities(finesse, 0, "strength", "dexterity");
        Abilities(finesse, 1, "dexterity", "strength");
        var parsed = Parse(finesse);
        parsed.Uses.Single(use => use.Mode == "melee").Abilities.Should().BeEquivalentTo("strength", "dexterity");
        parsed.Uses.Single(use => use.Delivery == "thrown").Abilities.Should().BeEquivalentTo("strength", "dexterity");
        // The permitted abilities remain a choice, not a preselected ability or modifier.
        parsed.Uses.Should().OnlyContain(use => use.Abilities.Count == 2);

        var ranged = Fixture();
        ranged["classification"] = "ranged";
        ranged["uses"]!.AsArray().RemoveAt(0);
        Abilities(ranged, 0, "dexterity");
        Parse(ranged).Uses.Single().Abilities.Should().Equal("dexterity");
    }

    [TestMethod]
    public void RejectsAnActualSuccessorJavelinWithIncompatibleThrownAbility()
    {
        var root = JsonNode.Parse(File.ReadAllText(SourcePath()))!.AsObject();
        var item = root["elements"]!.AsArray().Single(element => element!["id"]!.GetValue<string>() == "srd521:item:javelin")!;
        item["properties"]![0]!["uses"]![1]!["abilities"] = new JsonArray("dexterity");
        Action interpret = () =>
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(root.ToJsonString()));
            var interpreter = new ContentPackInterpreter();
            _ = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        };
        interpret.Should().Throw<InvalidOperationException>();
    }

    private static JsonObject Fixture()
    {
        return JsonNode.Parse(_meleeThrown)!.AsObject();
    }

    private static void Abilities(JsonObject root, int index, params string[] abilities)
    {
        root["uses"]![index]!["abilities"] = new JsonArray(abilities.Select(value => (JsonNode?)JsonValue.Create(value)).ToArray());
    }

    private static WeaponProfileProperty Parse(JsonObject root)
    {
        using var document = JsonDocument.Parse(root.ToJsonString());
        return WeaponProfileProperty.Parse(document.RootElement);
    }

    private static string SourcePath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, "src", "rulesets", "Starlights.RuleSets.DND5E5",
                "Content", "srd-5.2.1-f05-1.2.0.json");
            if (File.Exists(path))
            {
                return path;
            }
            directory = directory.Parent;
        }
        throw new FileNotFoundException("The assigned successor content was not found.");
    }
}

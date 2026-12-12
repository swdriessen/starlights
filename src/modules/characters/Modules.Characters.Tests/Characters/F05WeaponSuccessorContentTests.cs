using System.Security.Cryptography;
using System.Text.Json;
using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class F05WeaponSuccessorContentTests
{
    private const string _contentDirectory = "src/rulesets/Starlights.RuleSets.DND5E5/Content";
    private const string _retiredDigest = "565BA5627FAA8B1F107E82B9882A230DE18AE9031BCAFBD65C03EBF667F82E04";
    private const string _currentDigest = "3281420A7B3F4AB36334D3474F88143CD0A83E4AB9FBFE67E889284EFFE7FEFD";

    [TestMethod]
    public void RetiredWeaponArtifactRemainsBytePinnedButIsNotInterpreted()
    {
        var bytes = File.ReadAllBytes(PathFor("srd-5.2.1-f05-1.2.0.json"));
        Convert.ToHexString(SHA256.HashData(bytes)).Should().Be(_retiredDigest);
        using var stream = new MemoryStream(bytes);
        var interpreter = new ContentPackInterpreter();
        var document = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream);

        document.Id.Should().Be("srd-5.2.1-f05");
        document.Version.Should().Be("1.2.0");
        document.RawPackSha256.Should().Be(_retiredDigest);
        Action interpret = () => interpreter.Interpret(document);
        interpret.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void RangedThrownUsesRemainDistinctFromMeleeThrownProfiles()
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

        var current = InterpretCurrentPack();
        current.Elements["srd521:item:javelin"].Property<WeaponProfileProperty>()!.Classification.Should().Be("melee");
    }

    [TestMethod]
    public void WeaponProfileParserRejectsMalformedAndUnsupportedShapes()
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
            valid.Replace("\"trainingCategory\":\"simple\"", "\"trainingCategory\":\"exotic\"", StringComparison.Ordinal),
            valid.Replace("\"mastery\":\"Vex\"", "\"mastery\":\"other\"", StringComparison.Ordinal),
            valid.Replace("\"traits\":[\"ammunition\",\"two-handed\"]", "\"traits\":[\"ammunition\",\"unknown\"]", StringComparison.Ordinal),
            valid.Replace("\"hands\":2", "\"hands\":0", StringComparison.Ordinal),
            valid.Replace("\"damage\":\"1d6\"", "\"damage\":\"2d7\"", StringComparison.Ordinal),
            valid.Replace("\"damageType\":\"piercing\"", "\"damageType\":\"fire\"", StringComparison.Ordinal),
            valid.Replace("\"abilities\":[\"dexterity\"]", "\"abilities\":[\"intelligence\"]", StringComparison.Ordinal),
            valid.Replace("\"long\":320", "\"long\":79", StringComparison.Ordinal),
            valid.Replace("\"ammunitionItemId\":\"srd521:item:arrows\"", "\"ammunitionItemId\":null", StringComparison.Ordinal)
        ];
        foreach (var json in invalid)
        {
            using var invalidDocument = JsonDocument.Parse(json);
            Action parse = () => WeaponProfileProperty.Parse(invalidDocument.RootElement);
            parse.Should().Throw<InvalidOperationException>();
        }
    }

    private static ContentPack InterpretCurrentPack()
    {
        using var stream = File.OpenRead(PathFor("srd-5.2.1-fighter-authored-1.8.0.json"));
        var interpreter = new ContentPackInterpreter();
        return interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
    }

    private static string PathFor(string file)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, _contentDirectory, file);
            if (File.Exists(path))
            {
                return path;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("The assigned content resource was not found.", file);
    }
}

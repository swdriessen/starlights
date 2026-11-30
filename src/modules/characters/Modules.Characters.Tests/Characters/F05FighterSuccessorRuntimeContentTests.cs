using System.Text;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class F05FighterSuccessorRuntimeContentTests
{
    [TestMethod]
    [DataRow("missing-profile")]
    [DataRow("wrong-profile")]
    [DataRow("wrong-reference")]
    [DataRow("duplicate-reference")]
    [DataRow("missing-mastery")]
    public void FighterSuccessorRejectsMissingOrInconsistentRequiredDeclarations(string mutation)
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.3.0.json")!;
        using var reader = new StreamReader(stream);
        var root = JsonNode.Parse(reader.ReadToEnd())!;
        var elements = root["elements"]!.AsArray();
        JsonNode Element(string id) => elements.Single(element => element!["id"]!.GetValue<string>() == id)!;
        var item = Element("srd521:item:greatclub");
        var mastery = Element("srd521:mastery:greatclub");
        switch (mutation)
        {
            case "missing-profile":
                item["properties"] = new JsonArray();
                break;
            case "wrong-profile":
                item["properties"]![0]!["uses"]![0]!["damage"] = "1d6";
                break;
            case "wrong-reference":
                mastery["properties"]![0]!["weapon"] = "srd521:item:maul";
                break;
            case "duplicate-reference":
                Element("srd521:mastery:mace")["properties"]![0]!["weapon"] = "srd521:item:flail";
                break;
            case "missing-mastery":
                elements.Remove(mastery);
                break;
        }
        var interpreter = new ContentPackInterpreter();
        var contentReader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        using var mutated = new MemoryStream(Encoding.UTF8.GetBytes(root.ToJsonString()));
        Action load = () => interpreter.Interpret(contentReader.Read(mutated));
        load.Should().Throw<InvalidOperationException>();
    }
}

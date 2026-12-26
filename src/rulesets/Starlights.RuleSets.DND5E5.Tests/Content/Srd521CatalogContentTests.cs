using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Tests.Content;

[TestClass]
public sealed class Srd521CatalogContentTests
{
    [TestMethod]
    public void Read_Srd521Catalog_InterpretsComposedFragments()
    {
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var catalog = CatalogDirectory();
        using var manifestStream = File.OpenRead(Path.Combine(catalog, "manifest.json"));
        var manifest = JsonNode.Parse(manifestStream)!.AsObject();
        var fragments = manifest["fragments"]!.AsArray().Select(node => node!.GetValue<string>()).ToArray();
        var pack = interpreter.Interpret(reader.Read(Compose(manifest, catalog, fragments)));
        pack.PackId.Should().Be("srd521");
        pack.Version.Should().Be("3.0.0");
        pack.Elements["srd521:character:adventurer"].Type.Should().Be("character");
        pack.Elements["srd521:class:fighter"].Type.Should().Be("class");
        pack.Elements["srd521:species:human"].Type.Should().Be("species");
        pack.Elements["srd521:item:longbow"].Property<WeaponProfileProperty>().Should().NotBeNull();
        pack.Elements.Count.Should().BeGreaterThan(500);
    }

    private static string CatalogDirectory()
    {
        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
            "Starlights.RuleSets.DND5E5", "Content", "srd521"));
    }

    private static string Compose(JsonObject manifest, string catalog, IReadOnlyList<string> fragments)
    {
        var envelope = JsonNode.Parse(manifest.ToJsonString())!.AsObject();
        var elements = new JsonArray();
        foreach (var fragmentName in fragments)
        {
            var path = Path.Combine(catalog, fragmentName.Replace('/', Path.DirectorySeparatorChar));
            using var fragmentStream = File.OpenRead(path);
            foreach (var element in JsonNode.Parse(fragmentStream)!["elements"]!.AsArray())
            {
                elements.Add(element!.DeepClone());
            }
        }

        envelope.Remove("fragments");
        envelope["elements"] = elements;
        return envelope.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }
}

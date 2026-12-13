using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;

namespace Starlights.RuleSets.Core.Tests.Content;

[TestClass]
public sealed class ContentPackCatalogTests
{
    [TestMethod]
    public void StoresFeatureOnlyExactVersionsWithoutCharacterAdmission()
    {
        // arrange
        const string json = """
            {"format":"starlights-content/1","id":"demo","version":"1.0.0",
             "name":"Demo","licence":"MIT","attribution":"Synthetic fixture",
             "elements":[{"id":"demo:feature","name":"Feature","type":"feature",
                          "ruleset":"DEMO","rules":[]}]}
            """;
        var reader = new ContentPackReader(new RulesetContentRegistry([new DemoRegistration()]));
        var first = reader.Read(json);
        var second = reader.Read(json.Replace("1.0.0", "1.0.1", StringComparison.Ordinal));
        var catalog = new ContentPackCatalog();

        // act
        catalog.Add(first);
        catalog.Add(second);

        // assert
        catalog.Contains(first.Id, first.Version).Should().BeTrue();
        catalog.GetRequired(first.Id, first.Version).Should().BeSameAs(first);
        catalog.GetRequired(second.Id, second.Version).RawPackSha256.Should().Be(second.RawPackSha256);
        Action duplicate = () => catalog.Add(first);
        duplicate.Should().Throw<InvalidOperationException>()
            .WithMessage("Bundled content duplicates an exact pack identity.");
        Action missing = () => catalog.GetRequired(first.Id, "1.0.2");
        missing.Should().Throw<KeyNotFoundException>();
    }

    private sealed class DemoRegistration : IRulesetContentRegistration
    {
        public string RulesetId => "DEMO";
    }
}

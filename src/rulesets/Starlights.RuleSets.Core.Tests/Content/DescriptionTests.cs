using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Content.Components;

namespace Starlights.RuleSets.Core.Tests.Content;

[TestClass]
public sealed class DescriptionTests
{
    private const string _demoPack = """
        {
          "format": "starlights-content/1",
          "id": "demo",
          "version": "0.1.0",
          "name": "Demo Pack",
          "licence": "CC-BY-4.0",
          "attribution": "Original Starlights demo fixture for parsing tests.",
          "elements": [
            {
              "id": "demo:feature:steady-hand",
              "name": "Steady Hand",
              "type": "feature",
              "ruleset": "DEMO",
              "description": "Your careful training helps you keep your balance.",
              "rules": []
            }
          ]
        }
        """;

    [TestMethod]
    public void Read_ParsesAnElementDescriptionIntoItsComponent()
    {
        // arrange
        var reader = new ContentPackReader(new RulesetContentRegistry([new DemoRulesetRegistration()]));

        // act
        var document = reader.Read(_demoPack);

        // assert
        var description = document.Elements.Values.Single().GetComponent<ContentDescriptionComponent>();
        description.Should().NotBeNull();
        description!.Text.Should().Be("Your careful training helps you keep your balance.");
    }

    [TestMethod]
    public void Read_ReturnsNoDescriptionComponentWhenItIsOmitted()
    {
        // arrange
        var reader = new ContentPackReader(new RulesetContentRegistry([new DemoRulesetRegistration()]));
        var json = _demoPack.Replace(
            "\"description\": \"Your careful training helps you keep your balance.\",",
            string.Empty, StringComparison.Ordinal);

        // act
        var document = reader.Read(json);

        // assert
        document.Elements.Values.Single().GetComponent<ContentDescriptionComponent>().Should().BeNull();
    }

    [TestMethod]
    public void Read_RejectsADescriptionThatIsNotText()
    {
        // arrange
        var reader = new ContentPackReader(new RulesetContentRegistry([new DemoRulesetRegistration()]));
        var json = _demoPack.Replace(
            "\"Your careful training helps you keep your balance.\",",
            "5,", StringComparison.Ordinal);

        // act
        var read = () => reader.Read(json);

        // assert
        read.Should().Throw<InvalidOperationException>();
    }

    private sealed class DemoRulesetRegistration : IRulesetContentRegistration
    {
        public string RulesetId => "DEMO";
    }
}

using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Content.Components;
using Starlights.RuleSets.Core.Content.Rules;

namespace Modules.Rulesets.Tests.Content;

[TestClass]
public sealed class CommonComponentTests
{
    [TestMethod]
    public void Read_AttachesSharedComponentsAndRetainsUnsupportedRules()
    {
        // arrange
        var json = Pack("""
            "description":"A shared description.",
            "requirement":{"subject":"example","fact":"ready","is":true},
            "sheet":{"values":{"label":{"kind":"example"}},"entries":[{"id":"reminder","name":"Reminder","description":"Text","usage":"Once"}]},
            "sorting":2.5,
            "rules":[
              {"id":"known","kind":"grant","target":"demo:feature:target"},
              {"id":"future","kind":"future","payload":true}
            ]
            """);
        var reader = new ContentPackReader(new RulesetContentRegistry([new Registration()]));

        // act
        var element = reader.Read(json).Elements.Values.Single();

        // assert
        element.GetComponent<ContentDescriptionComponent>()!.Text.Should().Be("A shared description.");
        element.GetComponent<ContentRequirementComponent>()!.Declaration.GetProperty("fact").GetString()
            .Should().Be("ready");
        element.GetComponent<ContentSheetComponent>()!.Entries.Single().Id.Should().Be("reminder");
        element.GetComponent<ContentSortingComponent>()!.Order.Should().Be(2.5);
        element.GetComponent<ContentRulesComponent>()!.Rules.Select(rule => rule.Kind)
            .Should().Equal("grant", "future");
        element.GetComponent<ContentRulesComponent>()!.Rules.OfType<UnevaluatedContentRuleDefinition>()
            .Should().ContainSingle().Which.Declaration.GetProperty("payload").GetBoolean().Should().BeTrue();
    }

    [TestMethod]
    public void Read_UnsupportedCommonRuleRequiresStrictReader()
    {
        // arrange
        var reader = new ContentPackReader(new RulesetContentRegistry([new Registration()]));
        var element = reader.Read(Pack("""
            "rules":[{"id":"future","kind":"future"}]
            """)).Elements.Values.Single();

        // act
        var read = () => new ContentRuleReaders().Read(element);

        // assert
        read.Should().Throw<ContentRuleReadException>().WithMessage("*future*registered*");
    }

    [TestMethod]
    [DataRow("\"rules\":[]")]
    public void Read_AcceptsValidEmptyComponents(string declarations)
    {
        // arrange
        var reader = new ContentPackReader(new RulesetContentRegistry([new Registration()]));

        // act
        var read = () => reader.Read(Pack(declarations));

        // assert
        read.Should().NotThrow();
    }

    [TestMethod]
    [DataRow("\"rules\":[] ,\"requirement\":null")]
    [DataRow("\"rules\":[] ,\"sheet\":null")]
    [DataRow("\"rules\":[] ,\"sheet\":{\"entries\":{}}")]
    [DataRow("\"rules\":[] ,\"sheet\":{\"entries\":[{\"id\":\"a\"},{\"id\":\"a\"}]}")]
    [DataRow("\"rules\":[] ,\"sorting\":\"2\"")]
    public void Read_RejectsMalformedOptionalComponents(string declarations)
    {
        // arrange
        var reader = new ContentPackReader(new RulesetContentRegistry([new Registration()]));

        // act
        var read = () => reader.Read(Pack(declarations));

        // assert
        read.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void Read_RejectsNonFiniteSortingNumbers()
    {
        // arrange
        var reader = new ContentPackReader(new RulesetContentRegistry([new Registration()]));

        // act
        var read = () => reader.Read(Pack("\"rules\":[] ,\"sorting\":1e400"));

        // assert
        read.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void Read_ClonesComponentDeclarationsBeyondTheDocumentLifetime()
    {
        // arrange
        var reader = new ContentPackReader(new RulesetContentRegistry([new Registration()]));

        // act
        var element = reader.Read(Pack("""
            "requirement":{"subject":"example"},
            "sheet":{"values":{"label":{"kind":"text","value":"Ready"}},"entries":[{"id":"entry"}]},
            "rules":[]
            """)).Elements.Values.Single();

        // assert
        element.GetComponent<ContentRequirementComponent>()!.Declaration.GetProperty("subject").GetString()
            .Should().Be("example");
        element.GetComponent<ContentSheetComponent>()!.Values["label"].GetProperty("value").GetString()
            .Should().Be("Ready");
    }

    [TestMethod]
    public void Read_RejectsAMissingRulesComponent()
    {
        // arrange
        var reader = new ContentPackReader(new RulesetContentRegistry([new Registration()]));

        // act
        var read = () => reader.Read(Pack(""));

        // assert
        read.Should().Throw<InvalidOperationException>();
    }

    private static string Pack(string declarations)
    {
        var suffix = string.IsNullOrWhiteSpace(declarations) ? string.Empty : $",{declarations}";
        return $$"""
            {"format":"starlights-content/1","id":"demo","version":"1.0.0","name":"Demo",
             "licence":"MIT","attribution":"Synthetic common-component fixture.",
             "elements":[{"id":"demo:feature:root","name":"Root","type":"feature","ruleset":"DEMO"{{suffix}}}]}
            """;
    }

    private sealed class Registration : IRulesetContentRegistration
    {
        public string RulesetId => "DEMO";
    }
}

using AwesomeAssertions;
using Starlights.RuleSets.Core.Content.Rules;
using Starlights.RuleSets.Core.Content.Rules.Selection;

namespace Starlights.RuleSets.Core.Tests.Content.Rules.Selection;

[TestClass]
public sealed class SelectionRuleTests
{
    [TestMethod]
    public void Read_LoadsTheTypedSelectionByTypeFromDemoElementJson()
    {
        // arrange
        const string json = """{"id":"training","kind":"selection","options":{"type":"training"},"count":2}""";

        // act
        var rule = RuleTestContent.ReadRule<SelectionRuleDefinition>(json);

        // assert
        rule.Should().BeEquivalentTo(new SelectionRuleDefinition("training", "training", [], 2));
    }

    [TestMethod]
    public void Read_DefaultsOmittedCountWithoutImposingARulesetMaximum()
    {
        // arrange
        const string omitted = """{"id":"training","kind":"selection","options":{"type":"training"}}""";
        const string explicitCount = """{"id":"training","kind":"selection","options":{"type":"training"},"count":21}""";

        // act
        var defaultRule = RuleTestContent.ReadRule<SelectionRuleDefinition>(omitted);
        var countedRule = RuleTestContent.ReadRule<SelectionRuleDefinition>(explicitCount);

        // assert
        defaultRule.Count.Should().Be(1);
        countedRule.Count.Should().Be(21);
    }

    [TestMethod]
    public void Read_PreservesExactIdentitySelectorsAndTheirDeclarationOrder()
    {
        // arrange
        const string json = """
            {"id":"training","kind":"selection",
             "options":{"ids":["demo:training:B","demo:training:a","demo:training:a"]}}
            """;

        // act
        var rule = RuleTestContent.ReadRule<SelectionRuleDefinition>(json);

        // assert
        rule.OptionIds.Should().Equal("demo:training:B", "demo:training:a", "demo:training:a");
        rule.OptionType.Should().BeNull();
    }

    [TestMethod]
    public void Read_RetainsAnUninterpretedRequirement()
    {
        // arrange
        const string json = """
            {"id":"training","kind":"selection","options":{"type":"training"},
             "requirement":{"subject":"example","fact":"ready","is":true}}
            """;

        // act
        var rule = RuleTestContent.ReadRule<SelectionRuleDefinition>(json);

        // assert
        rule.Requirement!.Value.GetProperty("subject").GetString().Should().Be("example");
    }

    [TestMethod]
    [DataRow("""{}""")]
    [DataRow("""{"ids":[]}""")]
    [DataRow("""{"type":"training","ids":["demo:training:a"]}""")]
    [DataRow("""{"ids":[null]}""")]
    [DataRow("""{"type":"training","unknown":true}""")]
    public void Read_RejectsMissingAmbiguousOrInvalidSelectors(string options)
    {
        // arrange
        var element = RuleTestContent.ReadElement(
            $$"""[{"id":"training","kind":"selection","options":{{options}}}]""");
        var reader = new ContentRuleReaders();

        // act
        var read = () => reader.Read(element);

        // assert
        read.Should().Throw<ContentRuleReadException>();
    }
}

using System.Text.Json;
using AwesomeAssertions;
using Starlights.RuleSets.Core.Content.Rules;
using Starlights.RuleSets.Core.Content.Rules.Grant;

namespace Starlights.RuleSets.Core.Tests.Content.Rules.Grant;

[TestClass]
public sealed class GrantRuleTests
{
    [TestMethod]
    public void Read_LoadsTheTypedGrantFromDemoElementJson()
    {
        // arrange
        const string json = """{"id":"benefit","kind":"grant","target":"demo:feature:benefit"}""";

        // act
        var rule = RuleTestContent.ReadRule<GrantRuleDefinition>(json);

        // assert
        rule.Should().BeEquivalentTo(new GrantRuleDefinition("benefit", "demo:feature:benefit"));
    }

    [TestMethod]
    public void Read_RetainsRequirementDataBeyondTheOriginalJsonLifetime()
    {
        // arrange
        GrantRuleDefinition rule;
        const string json = """
            {"id":"benefit","kind":"grant","target":"demo:feature:benefit",
             "requirement":{"subject":"example","fact":"ready","is":true}}
            """;

        // act
        using (var document = JsonDocument.Parse(json))
        {
            rule = new GrantRuleReader().Read(document.RootElement).Should().BeOfType<GrantRuleDefinition>().Which;
        }

        // assert
        rule.Requirement!.Value.GetProperty("fact").GetString().Should().Be("ready");
    }

    [TestMethod]
    [DataRow("""{"id":"benefit","kind":"grant"}""")]
    [DataRow("""{"id":"benefit","kind":"grant","target":""}""")]
    [DataRow("""{"kind":"grant","target":"demo:feature:benefit"}""")]
    [DataRow("""{"id":"benefit","kind":"grant","target":"demo:feature:benefit","unknown":true}""")]
    [DataRow("""{"id":"benefit","kind":"grant","target":"demo:feature:benefit","count":1}""")]
    public void Read_RejectsInvalidGrantDeclarations(string json)
    {
        // arrange
        var element = RuleTestContent.ReadElement($"[{json}]");
        var reader = new ContentRuleReaders();

        // act
        var read = () => reader.Read(element);

        // assert
        read.Should().Throw<ContentRuleReadException>();
    }
}

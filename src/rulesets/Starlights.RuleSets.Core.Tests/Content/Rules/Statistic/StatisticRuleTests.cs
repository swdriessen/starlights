using AwesomeAssertions;
using Starlights.RuleSets.Core.Content.Rules;
using Starlights.RuleSets.Core.Content.Rules.Statistic;

namespace Starlights.RuleSets.Core.Tests.Content.Rules.Statistic;

[TestClass]
public sealed class StatisticRuleTests
{
    [TestMethod]
    [DataRow("2", "2")]
    [DataRow("-3", "-3")]
    [DataRow("\"floor(level / 2)\"", "floor(level / 2)")]
    public void Read_LoadsAnInvariantValueFromDemoElementJson(string jsonValue, string expected)
    {
        // arrange
        var json = $$"""
            {"id":"bonus","kind":"statistic","target":{"subject":"character","statistic":"example.bonus"},
             "operation":"increase","value":{{jsonValue}}}
            """;

        // act
        var rule = RuleTestContent.ReadRule<StatisticRuleDefinition>(json);

        // assert
        rule.Value.Should().Be(expected);
    }

    [TestMethod]
    public void Read_LeavesSubjectOperationAndRequirementMeaningToTheRuleset()
    {
        // arrange
        const string json = """
            {"id":"ticks","kind":"statistic","target":{"subject":"clock","statistic":"ticks"},
             "operation":"replace","value":"custom-expression()",
             "requirement":{"subject":"clock","fact":"running","is":true}}
            """;

        // act
        var rule = RuleTestContent.ReadRule<StatisticRuleDefinition>(json);

        // assert
        rule.Subject.Should().Be("clock");
        rule.Operation.Should().Be("replace");
        rule.Value.Should().Be("custom-expression()");
        rule.Requirement!.Value.GetProperty("fact").GetString().Should().Be("running");
    }

    [TestMethod]
    public void Read_RejectsCountOnAStatistic()
    {
        // arrange
        var element = RuleTestContent.ReadElement("""
            [{"id":"bonus","kind":"statistic","target":{"subject":"character","statistic":"example.bonus"},
              "operation":"increase","value":1,"count":1}]
            """);
        var reader = new ContentRuleReaders();

        // act
        var read = () => reader.Read(element);

        // assert
        read.Should().Throw<ContentRuleReadException>();
    }

    [TestMethod]
    [DataRow("""{"subject":"character"}""")]
    [DataRow("""{"statistic":"example.bonus"}""")]
    [DataRow("""{"subject":"character","statistic":""}""")]
    [DataRow("""{"subject":"character","statistic":"example.bonus","unknown":true}""")]
    public void Read_RejectsInvalidTargetStructures(string target)
    {
        // arrange
        var element = RuleTestContent.ReadElement(
            $$"""[{"id":"bonus","kind":"statistic","target":{{target}},"operation":"increase","value":1}]""");
        var reader = new ContentRuleReaders();

        // act
        var read = () => reader.Read(element);

        // assert
        read.Should().Throw<ContentRuleReadException>();
    }
}

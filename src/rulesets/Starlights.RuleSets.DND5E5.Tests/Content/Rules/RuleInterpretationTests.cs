using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Tests.Content.Rules;

[TestClass]
public sealed class RuleInterpretationTests
{
    [TestMethod]
    [DataRow("grant")]
    [DataRow("selection")]
    public void Interpret_TranslatesTheSharedRuleRequirement(string kind)
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var rule = Rule(kind, extra: ""","requirement":{"subject":"character","statistic":"example.score","atLeast":10}""");
        var document = Read(rule);

        // act
        var pack = interpreter.Interpret(document);

        // assert
        pack.Elements["demo:feature:root"].Rules.Single().Requirement
            .Should().BeEquivalentTo(new StatisticValueRequirement("example.score", 10));
    }

    [TestMethod]
    public void Interpret_RetainsTheExistingArmorCondition()
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var document = Read(Rule("statistic",
            extra: ""","requirement":{"subject":"character","fact":"wearing-armor","is":true}"""));

        // act
        var pack = interpreter.Interpret(document);

        // assert
        pack.Elements["demo:feature:root"].Rules.Single().RequiresArmor.Should().BeTrue();
    }

    [TestMethod]
    [DataRow("1")]
    [DataRow("20")]
    public void Interpret_PreservesSelectionCountBoundaryValues(string count)
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var document = Read(Rule("selection", count));

        // act
        var pack = interpreter.Interpret(document);

        // assert
        pack.Elements["demo:feature:root"].Rules.OfType<SelectionContentRule>().Single().Count
            .Should().Be(int.Parse(count));
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("21")]
    public void Interpret_RejectsSelectionCountsOutsideTheExistingBounds(string count)
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var document = Read(Rule("selection", count));

        // act
        var interpret = () => interpreter.Interpret(document);

        // assert
        interpret.Should().Throw<InvalidOperationException>()
            .WithMessage("*D&D mechanics content contains an unsupported or invalid declaration*");
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(20)]
    public void Interpret_PreservesProgressionCountBoundaryValues(int count)
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var document = Read(Rule("selection", extra: $$"""
            ,"countByProgression":{"subject":"current-or-nearest","progression":"class-level",
            "thresholds":[{"atLeast":1,"count":{{count}}}]}
            """));

        // act
        var pack = interpreter.Interpret(document);

        // assert
        pack.Elements["demo:feature:root"].Rules.OfType<SelectionContentRule>().Single()
            .CountByProgression!.Thresholds.Single().Count.Should().Be(count);
    }

    [TestMethod]
    public void Interpret_RejectsProgressionCountAboveExistingBound()
    {
        var interpreter = new ContentPackInterpreter();
        var document = Read(Rule("selection", extra: """
            ,"countByProgression":{"subject":"current-or-nearest","progression":"class-level",
            "thresholds":[{"atLeast":1,"count":1},{"atLeast":4,"count":21}]}
            """));

        var interpret = () => interpreter.Interpret(document);

        interpret.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    [DataRow("grant")]
    [DataRow("statistic")]
    public void Interpret_RejectsCountOnNonSelectionRules(string kind)
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var document = Read(Rule(kind, "1"));

        // act
        var interpret = () => interpreter.Interpret(document);

        // assert
        interpret.Should().Throw<InvalidOperationException>()
            .WithMessage("*D&D mechanics content contains an unsupported or invalid declaration*")
            .WithInnerException<Starlights.RuleSets.Core.Content.Rules.ContentRuleReadException>();
    }

    [TestMethod]
    [DataRow("""{"id":"bonus","kind":"statistic","target":{"subject":"item","statistic":"example.score"},"operation":"increase","value":2}""")]
    [DataRow("""{"id":"bonus","kind":"statistic","target":{"subject":"character","statistic":"example.score"},"operation":"replace","value":2}""")]
    [DataRow("""{"id":"bonus","kind":"statistic","target":{"subject":"character","statistic":"example.score"},"operation":"increase","value":"custom-expression()"}""")]
    [DataRow("""{"id":"bonus","kind":"statistic","target":{"subject":"character","statistic":"example.score"},"operation":"increase","value":2,"requirement":{"subject":"character","fact":"wearing-armor","is":false}}""")]
    public void Interpret_KeepsStatisticVocabularyValidationInDnd(string rule)
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var document = Read(rule);

        // act
        var interpret = () => interpreter.Interpret(document);

        // assert
        interpret.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void Interpret_TranslatesStructuralErrorsWithoutLosingTheirCause()
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var document = Read("""{"id":"future","kind":"future"}""");

        // act
        var interpret = () => interpreter.Interpret(document);

        // assert
        interpret.Should().Throw<InvalidOperationException>()
            .WithMessage("*D&D mechanics content contains an unsupported or invalid declaration*")
            .WithInnerException<Starlights.RuleSets.Core.Content.Rules.ContentRuleReadException>();
    }

    private static string Rule(string kind, string? count = null, string extra = "")
    {
        var body = kind switch
        {
            "grant" => "\"target\":\"demo:feature:target\"",
            "selection" => "\"options\":{\"ids\":[\"demo:feature:target\"]}",
            "statistic" => "\"target\":{\"subject\":\"character\",\"statistic\":\"example.score\"},\"operation\":\"increase\",\"value\":2",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        var declaredCount = count is null ? string.Empty : $",\"count\":{count}";
        return $$"""{"id":"example","kind":"{{kind}}",{{body}}{{declaredCount}}{{extra}}}""";
    }

    private static ContentPackDocument Read(string rule)
    {
        var json = $$"""
            {
              "format":"starlights-content/1","id":"demo","version":"1.0.0","name":"Rule demo",
              "licence":"MIT","attribution":"Original synthetic rule interpretation fixture.",
              "elements":[
                {"id":"demo:feature:root","name":"Root","type":"feature","ruleset":"DND5E5","rules":[{{rule}}]},
                {"id":"demo:feature:target","name":"Target","type":"feature","ruleset":"DND5E5",
                 "rules":[{"id":"score","kind":"statistic","target":{"subject":"character","statistic":"example.score"},
                           "operation":"increase","value":10}]}
              ]
            }
            """;
        var interpreter = new ContentPackInterpreter();
        return new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(json);
    }
}

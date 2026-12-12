using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Content.Rules.Selection;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Tests.Building;

[TestClass]
public sealed class ProgressionSelectionGraphTests
{
    [TestMethod]
    [DataRow(0, null, 0)]
    [DataRow(1, 3, 0)]
    [DataRow(4, 4, 4)]
    [DataRow(10, 5, 4)]
    [DataRow(16, 6, 4)]
    public void CountUsesAncestorAndSuppressesAllUnresolvedOrExcessAnswers(int level, int? expectedCount, int applied)
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(_content));
        const string classSelection = "test:character:one/class";
        const string selection = "test:character:one/class/test:class:one/choices";
        var choices = new Dictionary<string, IReadOnlyList<string>>
        {
            [classSelection] = ["test:class:one"],
            [selection] = ["test:feature:a", "test:feature:b", "test:feature:c", "test:feature:d"]
        };
        var advancement = new AuthoredAdvancementFacts(1,
            level == 0 ? [] : [new(Guid.NewGuid(), "test:class:one", classSelection, level, true)], []);
        var facts = new BuildFacts(choices, new Dictionary<string, int>(), [], null, null,
            sourceIds: ["test:source"]) { AuthoredAdvancement = advancement };
        var graph = new BuildOccurrenceGraph(pack, BuildEvaluationIntent.FromCompositionFacts(facts, ["test:source"]),
            null, _ => false, _ => false, advancement);

        // act
        graph.Apply("test:character:one", "test:character:one", 0);

        // assert
        var rule = graph.Decisions.Single(item => item.Id == selection).Rule;
        rule.EffectiveCount.Should().Be(expectedCount);
        rule.CountResolution?.Reason.Should().Be(level == 0 ? ProgressionSelectionCountReason.MissingProgression : null);
        graph.Occurrences.Count(item => item.Element.Id.StartsWith("test:feature:", StringComparison.Ordinal))
            .Should().Be(applied);
    }

    private const string _content = """
        {"format":"starlights-content/1","id":"test-pack","version":"1.0.0",
         "name":"Test","licence":"MIT","attribution":"Original synthetic test content.",
         "sources":[{"id":"test:source","name":"Test"}],"elements":[
          {"id":"test:character:one","name":"Character","type":"character","ruleset":"DND5E5","source":"test:source",
           "rules":[{"id":"class","kind":"selection","options":{"ids":["test:class:one"]}}]},
          {"id":"test:class:one","name":"Class","type":"class","ruleset":"DND5E5","source":"test:source",
           "properties":{"progression":{"key":"class-level","minimum":1,"maximum":20}},
           "rules":[{"id":"choices","kind":"selection","options":{"type":"feature"},
             "countByProgression":{"subject":"current-or-nearest","progression":"class-level",
               "thresholds":[{"atLeast":1,"count":3},{"atLeast":4,"count":4},
                             {"atLeast":10,"count":5},{"atLeast":16,"count":6}]}}]},
          {"id":"test:feature:a","name":"A","type":"feature","ruleset":"DND5E5","source":"test:source","rules":[]},
          {"id":"test:feature:b","name":"B","type":"feature","ruleset":"DND5E5","source":"test:source","rules":[]},
          {"id":"test:feature:c","name":"C","type":"feature","ruleset":"DND5E5","source":"test:source","rules":[]},
          {"id":"test:feature:d","name":"D","type":"feature","ruleset":"DND5E5","source":"test:source","rules":[]}
         ]}
        """;
}

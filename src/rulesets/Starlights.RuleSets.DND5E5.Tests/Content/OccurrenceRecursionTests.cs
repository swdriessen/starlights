using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Progression;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Tests.Content;

[TestClass]
public sealed class OccurrenceRecursionTests
{
    [TestMethod]
    public void ConditionalCycle_OnlyReportsTheActiveTraversedEdge()
    {
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var pack = interpreter.Interpret(reader.Read(_conditionalContent));
        BuildOccurrenceGraph Graph(IReadOnlySet<BuildOccurrenceGraph.RuleIdentity>? disabled)
        {
            return new(pack, BuildEvaluationIntent.FromCompositionFacts(BuildFacts.Empty, []),
                disabled, _ => false, _ => false);
        }
        var b = OccurrenceKey.Grant(OccurrenceKey.Root("test:a"), "to-b", "test:b");
        var inactive = Graph(new HashSet<BuildOccurrenceGraph.RuleIdentity>([new(b, "test:a/to-b", "to-a")]));
        inactive.Apply("test:a", "test:a", 0);
        inactive.RecursiveEdges.Should().BeEmpty();
        inactive.Occurrences.Select(item => item.Element.Id).Should().Equal("test:a", "test:b");

        var active = Graph(null);
        active.Apply("test:a", "test:a", 0);
        active.Occurrences.Select(item => item.Element.Id).Should().Equal("test:a", "test:b");
        var edge = active.RecursiveEdges.Should().ContainSingle().Subject;
        edge.ElementId.Should().Be("test:a");
        edge.RuleId.Should().Be("to-a");
        edge.Origin.Second.Should().Be("test:b");
        edge.Origin.Parent!.First.Should().Be("test:a");
    }

    [TestMethod]
    public void UnconditionalCycle_IsRejectedAtInterpretation()
    {
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var content = _conditionalContent.Replace(
            ""","requirement":{"subject":"character","statistic":"test.score","atLeast":1}""",
            "", StringComparison.Ordinal);
        var interpret = () => interpreter.Interpret(reader.Read(content));
        interpret.Should().Throw<InvalidOperationException>();
    }

    private const string _conditionalContent = """
        {
          "format":"starlights-content/1","id":"recursion-test","version":"1.0.0",
          "name":"Test","licence":"MIT","attribution":"Original synthetic test content.",
          "elements":[
            {"id":"test:a","name":"A","type":"feature","ruleset":"DND5E5","rules":[
              {"id":"score","kind":"statistic","target":{"subject":"character","statistic":"test.score"},"operation":"increase","value":1},
              {"id":"to-b","kind":"grant","target":"test:b"}
            ]},
            {"id":"test:b","name":"B","type":"feature","ruleset":"DND5E5","rules":[
              {"id":"to-a","kind":"grant","target":"test:a","requirement":{"subject":"character","statistic":"test.score","atLeast":1}}
            ]}
          ]
        }
        """;
}

using AwesomeAssertions;
using Starlights.RuleSets.Core.Computation;

namespace Starlights.RuleSets.Core.Tests.Computation;

[TestClass]
public sealed class StatisticDependencyEvaluatorTests
{
    [TestMethod]
    public void CyclesAndMissingInputsDoNotPreventIndependentStatistics()
    {
        var calls = 0;
        CompiledStatisticContribution[] sources =
        [
            new("a", "a", ["b"], get => get("b")),
            new("b", "b", ["a"], get => get("a")),
            new("missing-output", "missing", ["missing-input"], _ => { calls++; return 99; }),
            new("independent", "literal", [], _ => 7)
        ];
        var evaluator = new StatisticDependencyEvaluator(sources, (_, value) => value);

        evaluator.Calculate("a").Should().BeNull();
        evaluator.CycleStatistics.Should().BeEquivalentTo("a", "b");
        evaluator.Calculate("missing-output").Should().BeNull();
        calls.Should().Be(0);
        evaluator.Calculate("independent").Should().Be(7);
    }

    [TestMethod]
    public void ContributionsAreMemoizedAndUndeclaredDependenciesAreRejected()
    {
        var calls = 0;
        var evaluator = new StatisticDependencyEvaluator(
            [new("value", "value", [], _ => { calls++; return 3; }),
             new("bad", "bad", [], get => get("value"))], (_, value) => value);
        evaluator.Calculate("value").Should().Be(3);
        evaluator.Calculate("value").Should().Be(3);
        calls.Should().Be(1);
        Action invalid = () => evaluator.Calculate("bad");
        invalid.Should().Throw<InvalidOperationException>();
    }
}

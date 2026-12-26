using AwesomeAssertions;
using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building.Computation;
using Starlights.RuleSets.Core.Computation;
using Starlights.RuleSets.Core.Content.Rules.Selection;
using Starlights.RuleSets.Core.Progression;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class ComputationCompatibilityTests
{
    [TestMethod]
    public void ProgressionAndLevelResultsMatchThePublicCompatibilityEvaluators()
    {
        // arrange
        var root = OccurrenceKey.Root("root");
        var child = OccurrenceKey.Grant(root, "grant", "child");
        var leaf = OccurrenceKey.Grant(child, "grant", "leaf");
        var declaration = new ProgressionDeclaration("rank", 0, 20);
        var all = new HashSet<OccurrenceKey> { root, child, leaf };
        var incomplete = new HashSet<OccurrenceKey> { root, leaf };
        IReadOnlyList<ProgressionBinding>[] cases =
        [
            [], [new(root, declaration, 4)], [new(root, declaration, 4), new(child, declaration, null)],
            [new(child, declaration, 1), new(child, declaration, 2)], [new(child, declaration, 21)],
            [new(child, declaration, 0)]
        ];
        var requirements = new[]
        {
            new LevelRequirement(new LevelSubject.CharacterLevel(), 4),
            new LevelRequirement(new LevelSubject.CurrentOrNearest("rank"), 4)
        };

        // act and assert
        foreach (var graph in new[] { all, incomplete })
        {
            foreach (var bindings in cases)
            {
                CharacterProgressionResolver.Resolve(leaf, "rank", graph, bindings)
                    .Should().Be(ProgressionResolver.Resolve(leaf, "rank", graph, bindings));
                foreach (var requirement in requirements)
                {
                    foreach (var level in new int?[] { null, 3, 4 })
                    {
                        CharacterLevelRequirementEvaluator.Evaluate(requirement, leaf, level, graph, bindings)
                            .Should().Be(LevelRequirementEvaluator.Evaluate(requirement, leaf, level, graph, bindings));
                    }
                }
            }
        }
    }

    [TestMethod]
    public void ProgressionSelectionCountsMatchCompatibilityAcrossThresholdAndFailureCases()
    {
        // arrange
        using var json = JsonDocument.Parse("""
            {"id":"pick","kind":"selection","options":{"type":"feature"},"countByProgression":
             {"subject":"current-or-nearest","progression":"rank","thresholds":
              [{"atLeast":1,"count":3},{"atLeast":4,"count":4}]}}
            """);
        var count = ((SelectionRuleDefinition)new SelectionRuleReader().Read(json.RootElement)).CountByProgression!;
        var root = OccurrenceKey.Root("root");
        var child = OccurrenceKey.Grant(root, "grant", "child");
        var graph = new HashSet<OccurrenceKey> { root, child };
        var declaration = new ProgressionDeclaration("rank", 0, 20);
        IReadOnlyList<ProgressionBinding>[] cases =
        [
            [], [new(child, declaration, null)], [new(child, declaration, 0)],
            [new(child, declaration, 1)], [new(child, declaration, 4)], [new(child, declaration, 21)],
            [new(child, declaration, 1), new(child, declaration, 2)]
        ];

        // act and assert
        foreach (var bindings in cases)
        {
            CharacterProgressionSelectionCountEvaluator.Resolve(count, child, graph, bindings)
                .Should().Be(count.Resolve(child, graph, bindings));
        }
    }

    [TestMethod]
    public void ProgressionExceptionsMatchCompatibilityEvaluator()
    {
        // arrange
        var root = OccurrenceKey.Root("root");
        var graph = new HashSet<OccurrenceKey> { root };
        var cases = new (OccurrenceKey Origin, string Key, IReadOnlySet<OccurrenceKey> Occurrences,
            IReadOnlyList<ProgressionBinding> Bindings)[]
        {
            (null!, "rank", graph, []),
            (root, " ", graph, []),
            (root, "rank", null!, []),
            (root, "rank", graph, null!),
            (root, "rank", graph, [null!])
        };

        // act and assert
        foreach (var item in cases)
        {
            Action oldCall = () => ProgressionResolver.Resolve(item.Origin, item.Key, item.Occurrences, item.Bindings);
            Action newCall = () => CharacterProgressionResolver.Resolve(item.Origin, item.Key, item.Occurrences, item.Bindings);
            var oldError = oldCall.Should().Throw<ArgumentException>().Which;
            var newError = newCall.Should().Throw<ArgumentException>().Which;
            newError.GetType().Should().Be(oldError.GetType());
            newError.Message.Should().Be(oldError.Message);
            newError.ParamName.Should().Be(oldError.ParamName);
        }
    }

    [TestMethod]
    public void StatisticCyclesMissingDependenciesMemoizationAndErrorsMatchCompatibilityEvaluator()
    {
        // arrange
        var oldCalls = 0;
        var newCalls = 0;
        static CompiledStatisticContribution[] Sources(Action counted)
        {
            return
            [
                new("a", "a", ["b"], get => get("b")),
                new("b", "b", ["a"], get => get("a")),
                new("missing-output", "missing", ["missing-input"], _ => 99),
                new("value", "value", [], _ => { counted(); return 3; }),
                new("bad", "bad", [], get => get("value"))
            ];
        }
        var oldEvaluator = new StatisticDependencyEvaluator(Sources(() => oldCalls++), (_, value) => value);
        var newEvaluator = new CharacterStatisticDependencyEvaluator(Sources(() => newCalls++), (_, value) => value);

        // act and assert
        foreach (var id in new[] { "a", "b", "missing-output", "missing-input", "value", "value" })
        {
            newEvaluator.Calculate(id).Should().Be(oldEvaluator.Calculate(id));
        }
        newEvaluator.CycleStatistics.Should().BeEquivalentTo(oldEvaluator.CycleStatistics);
        newCalls.Should().Be(oldCalls).And.Be(1);
        Action oldError = () => oldEvaluator.Calculate("bad");
        Action newError = () => newEvaluator.Calculate("bad");
        newError.Should().Throw<InvalidOperationException>()
            .WithMessage(oldError.Should().Throw<InvalidOperationException>().Which.Message);
    }

    [TestMethod]
    public void StatisticOverflowAndFinalizerFailureMatchCompatibilityEvaluator()
    {
        // arrange
        CompiledStatisticContribution[] sources =
        [
            new("overflow", "first", [], _ => int.MaxValue),
            new("overflow", "second", [], _ => 1),
            new("failure", "failure", [], _ => 1)
        ];
        static int? Finish(string id, int? value)
        {
            return id == "failure" ? throw new InvalidOperationException("finish failed") : value;
        }
        var oldEvaluator = new StatisticDependencyEvaluator(sources, Finish);
        var newEvaluator = new CharacterStatisticDependencyEvaluator(sources, Finish);

        // act and assert
        foreach (var id in new[] { "overflow", "failure", "overflow", "failure" })
        {
            Action oldCall = () => oldEvaluator.Calculate(id);
            Action newCall = () => newEvaluator.Calculate(id);
            var oldError = oldCall.Should().Throw<Exception>().Which;
            var newError = newCall.Should().Throw<Exception>().Which;
            newError.GetType().Should().Be(oldError.GetType());
            newError.Message.Should().Be(oldError.Message);
        }
    }

    [TestMethod]
    public void NullResultsAreFinalizedAndCachedLikeCompatibilityEvaluator()
    {
        // arrange
        var oldFinalizations = 0;
        var newFinalizations = 0;
        CompiledStatisticContribution[] sources = [new("unavailable", "source", [], _ => null)];
        var oldEvaluator = new StatisticDependencyEvaluator(sources, (_, value) =>
        {
            oldFinalizations++;
            return value;
        });
        var newEvaluator = new CharacterStatisticDependencyEvaluator(sources, (_, value) =>
        {
            newFinalizations++;
            return value;
        });

        // act and assert
        for (var i = 0; i < 2; i++)
        {
            newEvaluator.Calculate("unavailable").Should().Be(oldEvaluator.Calculate("unavailable"));
        }
        newFinalizations.Should().Be(oldFinalizations).And.Be(1);
    }
}

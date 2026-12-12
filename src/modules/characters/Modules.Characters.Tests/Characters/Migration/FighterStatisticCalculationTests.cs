using AwesomeAssertions;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.Modules.Characters.Tests.Characters.Migration;

/// <summary>
/// Verifies the shared calculation kernel independently of composition or Hit Point authority.
/// </summary>
[TestClass]
public sealed class FighterStatisticCalculationTests
{
    [TestMethod]
    [DataRow(2, 1)]
    [DataRow(10, 7)]
    public void HitPointFloorAppliesAfterIndependentContributions(int independent, int expected)
    {
        var calculation = new BuildStatisticCalculation(new Dictionary<string, List<(string, string)>>
        {
            ["hit-points"] = [("-3", "ledger"), (independent.ToString(), "independent")]
        }, [], [], new HashSet<string>(), new HashSet<string>(["hit-points"]));
        calculation.Calculate("hit-points").Should().Be(expected);
    }

    /// <summary>
    /// Verifies actual effective increases, caps, modifiers and unknown dependencies.
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EffectiveConstitution_UsesQualifiedIncreasesAndDependencies(bool unresolved)
    {
        var sources = new Dictionary<string, List<(string, string)>>
        {
            ["constitution.score"] = [("14", "recorded-input"), ("2", "background")],
            ["constitution.modifier"] = [("floor((constitution.score - 10) / 2)", "modifier")]
        };
        var calculation = new BuildStatisticCalculation(sources,
            [new("constitution-element", "constitution", 20, true)],
            [new(4, "qualified-feat", 20, [new("constitution-element", 2)])],
            unresolved ? new HashSet<string>(["constitution-element"]) : new HashSet<string>(), new HashSet<string>());
        calculation.Calculate("constitution.score").Should().Be(unresolved ? null : 18);
        calculation.Calculate("constitution.modifier").Should().Be(unresolved ? null : 4);
        calculation.OrdinaryScores["constitution.score"].Should().Be(16);
        calculation.NumericContributions.Should().ContainSingle().Which.Applied.Should().Be(unresolved ? null : 2);
    }

    /// <summary>
    /// Verifies cycle identity and missing dependencies remain unresolved, not synthesized zero.
    /// </summary>
    [TestMethod]
    public void CyclesAndMissingInputs_AreNotNumbers()
    {
        var calculation = new BuildStatisticCalculation(new Dictionary<string, List<(string, string)>>
        {
            ["a"] = [("b", "a-source")],
            ["b"] = [("a", "b-source")],
            ["constitution.score"] = [("unrecorded.input", "absent-input")]
        }, [new("constitution-element", "constitution", 20, false)], [], new HashSet<string>(), new HashSet<string>());
        calculation.Calculate("a").Should().BeNull();
        calculation.CycleStatistics.Should().BeEquivalentTo("a", "b");
        calculation.Calculate("constitution.score").Should().BeNull();
        calculation.Calculate("hit-points").Should().BeNull();
    }

    /// <summary>
    /// Verifies evaluation owns its contribution inputs and does not change when caller lists mutate.
    /// </summary>
    [TestMethod]
    public void Contributions_AreCopiedBeforeEvaluation()
    {
        var sources = new Dictionary<string, List<(string, string)>>
        {
            ["constitution.score"] = [("14", "input")]
        };
        var calculation = new BuildStatisticCalculation(sources,
            [new("constitution-element", "constitution", 20, true)], [], new HashSet<string>(), new HashSet<string>());
        sources["constitution.score"][0] = ("3", "mutated");
        sources.Clear();
        calculation.Calculate("constitution.score").Should().Be(14);
    }
}

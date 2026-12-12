using AwesomeAssertions;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FeatAbilityIncreaseCalculatorTests
{
    [TestMethod]
    public void EarlierAsiIsLimitedBeforeLaterBoonWithoutLosingItsSource()
    {
        var baseline = new Dictionary<string, int?> { ["strength"] = 19 };
        var boon = Increase(19, "boon", 30, new FeatAbilityIncreaseCalculator.AbilityIncrease("strength", 1));
        var asi = Increase(4, "asi", 20, new FeatAbilityIncreaseCalculator.AbilityIncrease("strength", 2));
        var result = FeatAbilityIncreaseCalculator.Calculate(baseline, [boon, asi]);

        baseline["strength"].Should().Be(19);
        result.Scores["strength"].Should().Be(21);
        result.Contributions.Select(source => source.SourceOccurrenceId).Should().Equal("asi", "boon");
        result.Contributions[0].Requested.Should().Be(2);
        result.Contributions[0].Applied.Should().Be(1);
        result.Contributions[0].Suppressed.Should().Be(1);
        result.Contributions[1].Applied.Should().Be(1);
    }

    [TestMethod]
    public void RepeatedAsiDoesNotUseBoonMaximumAndRecalculatesAfterBaselineChange()
    {
        var increases = new[]
        {
            Increase(4, "first", 20, new FeatAbilityIncreaseCalculator.AbilityIncrease("strength", 2)),
            Increase(6, "second", 20, new FeatAbilityIncreaseCalculator.AbilityIncrease("strength", 2)),
            Increase(19, "boon", 30, new FeatAbilityIncreaseCalculator.AbilityIncrease("strength", 1))
        };
        var fromNineteen = FeatAbilityIncreaseCalculator.Calculate(new Dictionary<string, int?> { ["strength"] = 19 }, increases);
        fromNineteen.Scores["strength"].Should().Be(21);
        fromNineteen.Contributions.Select(source => source.Applied).Should().Equal(1, 0, 1);
        var fromSixteen = FeatAbilityIncreaseCalculator.Calculate(new Dictionary<string, int?> { ["strength"] = 16 }, increases);
        fromSixteen.Scores["strength"].Should().Be(21);
        fromSixteen.Contributions.Select(source => source.Applied).Should().Equal(2, 2, 1);
    }

    [TestMethod]
    public void MissingAbilityBaselineDoesNotFabricateAValueOrSuppressIndependentResults()
    {
        var result = FeatAbilityIncreaseCalculator.Calculate(
            new Dictionary<string, int?> { ["strength"] = null, ["constitution"] = 14 },
            [Increase(4, "asi", 20,
                new FeatAbilityIncreaseCalculator.AbilityIncrease("strength", 1),
                new FeatAbilityIncreaseCalculator.AbilityIncrease("constitution", 1))]);

        result.Scores["strength"].Should().BeNull();
        result.Scores["constitution"].Should().Be(15);
        result.Contributions[0].Applied.Should().BeNull();
        result.Contributions[0].Suppressed.Should().BeNull();
        result.Contributions[1].Applied.Should().Be(1);
        var missing = FeatAbilityIncreaseCalculator.Calculate(
            new Dictionary<string, int?>(),
            [Increase(4, "asi", 20, new FeatAbilityIncreaseCalculator.AbilityIncrease("strength", 2))]);
        missing.Scores["strength"].Should().BeNull();
    }

    [TestMethod]
    public void AmbiguousOrderAndMalformedShapesAreRejectedRatherThanChoosingWinners()
    {
        var baseline = new Dictionary<string, int?> { ["strength"] = 19 };
        var first = Increase(4, "first", 20, new FeatAbilityIncreaseCalculator.AbilityIncrease("strength", 2));
        var invalid = new[]
        {
            new[] { first, Increase(4, "second", 20, new FeatAbilityIncreaseCalculator.AbilityIncrease("strength", 2)) },
            new[] { first, Increase(6, "first", 20, new FeatAbilityIncreaseCalculator.AbilityIncrease("strength", 2)) },
            new[] { Increase(4, "invalid", 30, new FeatAbilityIncreaseCalculator.AbilityIncrease("strength", 2)) },
            new[] { Increase(4, "invalid", 20,
                new FeatAbilityIncreaseCalculator.AbilityIncrease("strength", 1),
                new FeatAbilityIncreaseCalculator.AbilityIncrease("strength", 1)) },
            new[] { Increase(4, "invalid", 20,
                new FeatAbilityIncreaseCalculator.AbilityIncrease("strength", 2),
                new FeatAbilityIncreaseCalculator.AbilityIncrease("constitution", 1)) }
        };
        foreach (var input in invalid)
        {
            Action calculate = () => FeatAbilityIncreaseCalculator.Calculate(baseline, input);
            calculate.Should().Throw<ArgumentException>();
        }
    }

    private static FeatAbilityIncreaseCalculator.Increase Increase(
        int level, string source, int maximum, params FeatAbilityIncreaseCalculator.AbilityIncrease[] abilities)
    {
        return new(level, source, maximum, abilities);
    }
}

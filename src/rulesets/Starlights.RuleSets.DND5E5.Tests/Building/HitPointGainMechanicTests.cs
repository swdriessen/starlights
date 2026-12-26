using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Progression;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.RuleSets.DND5E5.Tests.Building;

[TestClass]
public sealed class HitPointGainMechanicTests
{
    private static HitPointProgressionContext Binding(int level = 4)
    {
        var root = OccurrenceKey.Root("test:class:one");
        var entry = OccurrenceKey.Entry(root, "entry");
        var gain = new HitPointGainComponent(HitPointGainMechanic.SupportedKey, "class", "class-level",
            "class", "hit-points", 8, 8, "constitution.modifier", "automatic");
        return new(OccurrenceKey.Grant(entry, "test:grant:hp", "test:feature:hp"), root, entry,
            new ProgressionDeclaration("class-level", 1, 20), level,
            new CharacterContentBinding("test-pack", "1.0.0", "test:character:one"), gain);
    }

    [TestMethod]
    public void RegistryRejectsDuplicateAndMissingMechanics()
    {
        Action duplicate = () => _ = new DndMechanicRegistry([new HitPointGainMechanic(), new HitPointGainMechanic()]);
        duplicate.Should().Throw<InvalidOperationException>();
        var empty = new DndMechanicRegistry([]);
        Action missing = () => empty.Require(HitPointGainMechanic.SupportedKey);
        missing.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void MechanicAdjustsRetainedBasesAndDoesNotClampIndividualContributions()
    {
        var mechanic = new HitPointGainMechanic();
        var result = mechanic.Evaluate(new(
            Binding(), [new("entry", 1, 12, 2), new("entry", 2, 8, 2), new("entry", 3, 6, 2), new("entry", 4, 9, 2)],
            3));
        result.Contribution.Should().Be(39);
        result.Gains.Select(gain => gain.Contribution).Should().Equal(13, 9, 7, 10);
        var negative = mechanic.Evaluate(new(Binding(), [new("entry", 1, 1, 2)], -2));
        negative.Gains[0].Contribution.Should().Be(-3);
        negative.Contribution.Should().Be(-3);
    }

    [TestMethod]
    public void MissingInputOrPendingGainLeavesTheLedgerUnresolved()
    {
        var mechanic = new HitPointGainMechanic();
        mechanic.Evaluate(new(Binding(), [new("entry", 1, 12, 2)], null))
            .Contribution.Should().BeNull();
        mechanic.Evaluate(new(Binding(), [new("entry", 1, null, null)], 2))
            .Contribution.Should().BeNull();
        mechanic.Evaluate(new(Binding(1), [new("entry", 2, null, null)], 2))
            .Contribution.Should().Be(0);
        mechanic.Evaluate(new(Binding(), [], 2)).Contribution.Should().Be(0);
        Action duplicate = () => mechanic.Evaluate(new(Binding(), [new("entry", 1, 12, 2), new("entry", 1, 12, 2)], 2));
        duplicate.Should().Throw<InvalidOperationException>();
        Action mismatch = () => mechanic.Evaluate(new(Binding(), [new("other", 1, 12, 2)], 2));
        mismatch.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void LedgerArithmeticUsesCheckedOverflowWithoutAnAppliedBinding()
    {
        // arrange
        var inputs = new[] { new HitPointLedger.Gain("entry", 1, true, int.MaxValue, 0) };

        // act
        Action calculate = () => HitPointLedger.Evaluate(inputs, 1, true);

        // assert
        calculate.Should().Throw<OverflowException>();
    }
}

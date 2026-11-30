using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class F05WeaponAttackCalculatorTests
{
    [TestMethod]
    public void ArcheryUsesWeaponClassificationNotThrownAttackMode()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.2.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var bow = pack.Elements["srd521:item:shortbow"].Property<WeaponProfileProperty>()!;
        var javelin = pack.Elements["srd521:item:javelin"].Property<WeaponProfileProperty>()!;
        var modifiers = new Dictionary<string, int?> { ["strength"] = 3, ["dexterity"] = 2 };
        var bowAttack = FighterWeaponAttackCalculator.Calculate("bow", bow, bow.Uses.Single(),
            modifiers, 2, "fighter-proficiency", ["archery-occurrence"], true, true);
        bowAttack.ToHit.Should().Be(6);
        bowAttack.Damage.Should().Be("1d6+2 piercing");
        bowAttack.Contributions.Should().ContainSingle(item => item.Kind == "feat"
            && item.Source == "archery-occurrence" && item.Value == 2);
        var thrown = FighterWeaponAttackCalculator.Calculate("javelin", javelin,
            javelin.Uses.Single(use => use.Id == "thrown"), modifiers, 2, "fighter-proficiency",
            ["archery-occurrence"], true, null);
        thrown.ToHit.Should().Be(5);
        thrown.Contributions.Should().NotContain(item => item.Kind == "feat");
        var dartUse = new WeaponProfileProperty.Use("thrown", "Thrown", "ranged", "thrown",
            ["strength", "dexterity"], "1d4", "piercing", 1, null, new(20, 60), null);
        var dart = new WeaponProfileProperty("ranged", "simple", "Vex", ["thrown", "finesse"], [dartUse]);
        var dartAttack = FighterWeaponAttackCalculator.Calculate("dart", dart, dartUse,
            modifiers, 2, "fighter-proficiency", ["archery-occurrence"], true, null);
        dartAttack.ToHit.Should().Be(7);
        dartAttack.Damage.Should().Be("1d4+3 piercing");
        dartAttack.Contributions.Should().ContainSingle(item => item.Kind == "feat" && item.Value == 2);
        var unavailable = FighterWeaponAttackCalculator.Calculate("bow", bow, bow.Uses.Single(),
            modifiers, 2, "fighter-proficiency", ["archery-occurrence"], true, false);
        unavailable.ToHit.Should().BeNull();
        unavailable.Damage.Should().BeNull();
        unavailable.Issues.Should().NotBeEmpty();
        var noHands = FighterWeaponAttackCalculator.Calculate("bow", bow, bow.Uses.Single(),
            modifiers, 2, "fighter-proficiency", ["archery-occurrence"], false, true);
        noHands.ToHit.Should().BeNull();
        noHands.Issues.Should().NotBeEmpty();
    }
}

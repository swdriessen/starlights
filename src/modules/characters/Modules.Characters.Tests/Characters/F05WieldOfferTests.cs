using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class F05WieldOfferTests
{
    [TestMethod]
    public void OffersRequireKnownBodyAndEnumerateAuthoredUsesByExactHandSet()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.2.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var rules = new BuildRules(pack, new CharacterContentBinding(
            "srd-5.2.1-f05", "1.2.0", "srd521:character:default"));
        var original = (CharacterComposition)rules.Initialize(rules.Content);
        var facts = BuildRules.Facts(original);
        var owned = new CharacterComposition(original.Build, new BuildFacts(facts.Choices, facts.Inputs,
            [new EquipmentReceipt("fixture-package", "srd521:fighter-package:a", 0,
                [new OwnedItem("greatsword-owned", "srd521:item:greatsword", 1),
                 new OwnedItem("spear-owned", "srd521:item:spear", 1)])],
            facts.ArmorId, facts.WeaponId, facts.AbilityGeneration, facts.OptionOverrides,
            facts.SourceIds, facts.Advancement, facts.WieldIntents));
        var unknown = FighterWieldOffers.Project(rules, owned);
        unknown.Should().HaveCount(2).And.OnlyContain(offer => offer.State == "unresolved" && offer.Choices == null);
        var human = rules.RecordChoice(owned, "srd521:character:default/species", ["srd521:species:human"]);
        var offers = FighterWieldOffers.Project(rules, human);
        var sword = offers.Single(offer => offer.OwnedItemId == "greatsword-owned");
        sword.State.Should().Be("available");
        sword.AutomaticHandIds.Should().Equal("left", "right");
        sword.Choices.Should().ContainSingle().Which.Uses.Select(use => use.Id).Should().Equal("melee");
        var spear = offers.Single(offer => offer.OwnedItemId == "spear-owned");
        spear.AutomaticHandIds.Should().BeNull();
        spear.Choices.Should().HaveCount(3);
        spear.Choices!.Single(choice => choice.HandIds.Count == 2).Uses.Select(use => use.Id).Should().Equal("melee-two");
        spear.Choices.Where(choice => choice.HandIds.Count == 1)
            .Should().OnlyContain(choice => choice.Uses.Select(use => use.Id).SequenceEqual(new[] { "melee-one", "thrown" }));
    }
}

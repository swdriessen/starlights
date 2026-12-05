using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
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
        var key = new CharacterCapabilityKey("DND5E5", rules.Content.PackId, rules.Content.PackVersion,
            rules.Content.CharacterElementId, "character-advancement", 1);
        var provider = new CharacterAdvancementCapabilityProvider(key, pack.RawPackSha256,
            pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!, pack);
        var swordWielded = provider.Apply(human, new FighterWieldCommand("greatsword-owned", null));
        var swordFacts = BuildRules.Facts(swordWielded);
        swordFacts.WeaponId.Should().Be("greatsword-owned");
        swordFacts.WieldIntents.Should().ContainSingle().Which.HandIds.Should().Equal("left", "right");
        rules.View(swordWielded).SheetReady.Should().BeFalse();
        Action ambiguous = () => provider.Apply(swordWielded, new FighterWieldCommand("spear-owned", null));
        ambiguous.Should().Throw<FighterWieldEditException>();
        Action duplicate = () => provider.Apply(swordWielded, new FighterWieldCommand("spear-owned", ["left", "left"]));
        duplicate.Should().Throw<FighterWieldEditException>().Which.InvalidInput.Should().BeTrue();
        var spearWielded = provider.Apply(swordWielded, new FighterWieldCommand("spear-owned", ["right"]));
        var spearFacts = BuildRules.Facts(spearWielded);
        spearFacts.WeaponId.Should().Be("spear-owned");
        spearFacts.WieldIntents.Should().HaveCount(2);
        var unequipped = provider.Apply(spearWielded, new FighterWieldCommand(null, null));
        BuildRules.Facts(unequipped).WeaponId.Should().BeNull();
        BuildRules.Facts(unequipped).WieldIntents.Should().HaveCount(2);
        var cleared = provider.Apply(unequipped, new FighterClearWieldIntentCommand("greatsword-owned"));
        BuildRules.Facts(cleared).WieldIntents.Should().ContainSingle()
            .Which.OwnedItemId.Should().Be("spear-owned");
        var character = Character.Create(Guid.NewGuid(), "Wield fixture",
            new CharacterBuild(rules, rules.Content, human));
        character.ApplyCompositionEdit(rules, provider, new FighterWieldCommand("greatsword-owned", null), TestEditAcceptance.Candidate, provider);
        BuildRules.Facts(character.Build!.Composition).WieldIntents.Should().ContainSingle()
            .Which.HandIds.Should().Equal("left", "right");
    }
}

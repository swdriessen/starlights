using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class SuccessorFightingStyleRuntimeTests
{
    [TestMethod]
    public void DefenseIsQualifiedAndAppliesOnlyWhileWearingOwnedArmor()
    {
        var (rules, provider, character) = Fixture();
        const string fighter = "srd521:class:fighter";
        const string defense = "srd521:fighting-style:defense";
        var classId = $"{rules.Content.CharacterElementId}/class";
        var style = $"{classId}/{fighter}/fighting-style";
        var equipment = $"{classId}/{fighter}/equipment";
        character.RecordChoice(rules, classId, [fighter], TestEditAcceptance.Candidate, provider);
        var candidate = rules.View(character.Build!.Composition).Selections.Single(item => item.Id == style)
            .CandidateResults.Single(option => option.Element.Id == defense);
        candidate.Eligibility.State.Should().Be(EligibilityState.Eligible);
        character.RecordChoice(rules, style, [defense], TestEditAcceptance.Candidate, provider);
        character.ChangeAbilityGeneration(rules, "physical-dice", false, TestEditAcceptance.Candidate, provider);
        character.AssignAbilityScores(rules, new Dictionary<string, int> { ["dexterity"] = 10 }, TestEditAcceptance.Candidate, provider);
        var unarmored = rules.View(character.Build!.Composition);
        unarmored.Statistics.Single(stat => stat.Id == "armor-class").Value.Should().Be(10);
        unarmored.Entries.Should().Contain(entry => entry.Name == "Defense");

        character.RecordChoice(rules, equipment, ["srd521:fighter-package:a"], TestEditAcceptance.Candidate, provider);
        character.ClaimEquipment(rules, equipment, TestEditAcceptance.Candidate, provider);
        var armor = BuildRules.Facts(character.Build!.Composition).Receipts
            .SelectMany(receipt => receipt.Items).Single(item => item.ElementId == "srd521:item:chain-mail");
        character.Equip(rules, armor.Id, null, TestEditAcceptance.Candidate, provider);
        rules.View(character.Build!.Composition).Statistics.Single(stat => stat.Id == "armor-class")
            .Value.Should().Be(17);
        character.RecordChoice(rules, style, ["srd521:fighting-style:great-weapon-fighting"], TestEditAcceptance.Candidate, provider);
        var replaced = rules.View(character.Build!.Composition);
        replaced.Statistics.Single(stat => stat.Id == "armor-class").Value.Should().Be(16);
        replaced.Entries.Should().Contain(entry => entry.Name == "Great Weapon Fighting");
        character.RecordChoice(rules, style, [defense], TestEditAcceptance.Candidate, provider);
        rules.View(character.Build!.Composition).Statistics.Single(stat => stat.Id == "armor-class")
            .Value.Should().Be(17);
    }

    [TestMethod]
    public void UnverifiedOtherFeatOccurrenceDoesNotBecomeAFalseRepeatabilityWinner()
    {
        var (rules, provider, character) = Fixture();
        const string fighter = "srd521:class:fighter";
        const string defense = "srd521:fighting-style:defense";
        var classId = $"{rules.Content.CharacterElementId}/class";
        var style = $"{classId}/{fighter}/fighting-style";
        character.RecordChoice(rules, classId, [fighter], TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, style, [defense], TestEditAcceptance.Candidate, provider);
        var entry = Guid.Parse(BuildRules.Facts(character.Build!.Composition).Advancement!.Entries.Single().EntryId);
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry, 4,
            [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed),
             new(3, FighterAdvancementFacts.HitPointGainMethod.Fixed),
             new(4, FighterAdvancementFacts.HitPointGainMethod.Fixed)]), TestEditAcceptance.Candidate, provider);
        var composition = (CharacterComposition)character.Build!.Composition;
        var facts = BuildRules.Facts(composition);
        var advancement = facts.Advancement!;
        var retained = new FighterAdvancementFacts(2, advancement.Entries,
            [new(entry.ToString("D"), [fighter, "class-level:4"], "advancement", [defense])],
            advancement.HitPointGains, advancement.AbilityIncreases);
        var hypothetical = new CharacterComposition(composition.Build,
            new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, retained));
        var view = rules.View(hypothetical);
        var selection = view.Selections.Single(item => item.Id == style);
        selection.CandidateResults.Single(option => option.Element.Id == defense)
            .Eligibility.State.Should().Be(EligibilityState.Unresolved);
        selection.AnswerStatuses.Single().State.Should().Be(AnswerState.Invalid);
        view.Entries.Should().NotContain(entry => entry.Name == "Defense");
        BuildRules.Facts(hypothetical).Choices[style].Should().Equal(defense);
    }

    private static (BuildRules Rules, CharacterAdvancementCapabilityProvider Provider, Character Character) Fixture()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.1.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default");
        var key = new CharacterCapabilityKey("DND5E5", binding.PackId, binding.PackVersion,
            binding.CharacterElementId, "character-advancement", 1);
        var provider = new CharacterAdvancementCapabilityProvider(key, pack.RawPackSha256,
            pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!, pack);
        var rules = new BuildRules(pack, binding);
        var character = Character.Create(Guid.NewGuid(), "Fighter",
            new CharacterBuild(rules, binding, rules.Initialize(binding)));
        return (rules, provider, character);
    }
}

using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterClassFeatRuntimeTests
{
    private const string _fighter = "srd521:class:fighter";
    private const string _alert = "srd521:origin-feat:alert";
    private const string _defense = "srd521:fighting-style:defense";
    private const string _skilled = "srd521:origin-feat:skilled";

    [TestMethod]
    public void QualifiedAlertAndDefenseContributeOnlyWhileActiveAndArmorIsWorn()
    {
        var (rules, provider, character, entry) = Fixture();
        character.ChangeAbilityGeneration(rules, "physical-dice", false, TestEditAcceptance.Candidate, provider);
        character.AssignAbilityScores(rules, new Dictionary<string, int> { ["dexterity"] = 12 }, TestEditAcceptance.Candidate, provider);
        var fourth = Selection(entry, 4);
        var sixth = Selection(entry, 6);
        character.RecordChoice(rules, fourth, [_alert], TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, sixth, [_defense], TestEditAcceptance.Candidate, provider);
        var unarmored = rules.View(character.Build!.Composition);
        unarmored.Statistics.Single(stat => stat.Id == "initiative").Value.Should().Be(4);
        unarmored.Statistics.Single(stat => stat.Id == "armor-class").Value.Should().Be(11);
        unarmored.Entries.Should().ContainSingle(item => item.Name == "Alert");
        unarmored.Entries.Should().ContainSingle(item => item.Name == "Defense");
        var alertSource = FighterChoiceIdentity.Answer(entry, [_fighter, "class-level:4"], "advancement", _alert);
        unarmored.Statistics.Single(stat => stat.Id == "initiative").Sources.Should().Contain($"{alertSource}/initiative");

        var equipment = $"srd521:character:default/class/{_fighter}/equipment";
        character.RecordChoice(rules, equipment, ["srd521:fighter-package:a"], TestEditAcceptance.Candidate, provider);
        character.ClaimEquipment(rules, equipment, TestEditAcceptance.Candidate, provider);
        var armor = BuildRules.Facts(character.Build.Composition).Receipts.SelectMany(receipt => receipt.Items)
            .Single(item => item.ElementId == "srd521:item:chain-mail");
        character.Equip(rules, armor.Id, null, TestEditAcceptance.Candidate, provider);
        var armored = rules.View(character.Build.Composition);
        armored.Statistics.Single(stat => stat.Id == "armor-class").Value.Should().Be(17);
        var defenseSource = FighterChoiceIdentity.Answer(entry, [_fighter, "class-level:6"], "advancement", _defense);
        armored.Statistics.Single(stat => stat.Id == "armor-class").Sources.Should().Contain($"{defenseSource}/armor");
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry, 3, []), TestEditAcceptance.Candidate, provider);
        var lowered = rules.View(character.Build.Composition);
        lowered.Statistics.Single(stat => stat.Id == "armor-class").Value.Should().Be(16);
        lowered.Statistics.Single(stat => stat.Id == "initiative").Value.Should().Be(1);
        lowered.Entries.Should().NotContain(item => item.Name == "Alert" || item.Name == "Defense");
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry, 7, []), TestEditAcceptance.Candidate, provider);
        var restored = rules.View(character.Build.Composition);
        restored.Statistics.Single(stat => stat.Id == "armor-class").Value.Should().Be(17);
        restored.Statistics.Single(stat => stat.Id == "initiative").Value.Should().Be(4);
        var composition = (CharacterComposition)character.Build.Composition;
        var facts = BuildRules.Facts(composition);
        var withoutClass = facts.Choices.Where(pair => pair.Key != "srd521:character:default/class")
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var inconsistent = new CharacterComposition(composition.Build,
            new BuildFacts(withoutClass, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, facts.Advancement, facts.WieldIntents));
        var noClass = rules.View(inconsistent);
        noClass.Entries.Should().NotContain(item => item.Name == "Alert" || item.Name == "Defense");
        noClass.Statistics.Single(stat => stat.Id == "armor-class").Value.Should().Be(16);
    }

    [TestMethod]
    public void RepeatedClassSkilledKeepsDistinctChildrenAndDeduplicatesProficiency()
    {
        var (rules, provider, character, entry) = Fixture();
        var fourth = Selection(entry, 4);
        var sixth = Selection(entry, 6);
        character.RecordChoice(rules, fourth, [_skilled], TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, sixth, [_skilled], TestEditAcceptance.Candidate, provider);
        var view = rules.View(character.Build!.Composition);
        var firstSource = FighterChoiceIdentity.Answer(entry, [_fighter, "class-level:4"], "advancement", _skilled);
        var secondSource = FighterChoiceIdentity.Answer(entry, [_fighter, "class-level:6"], "advancement", _skilled);
        var first = view.Selections.Single(selection => selection.OriginId == firstSource);
        var second = view.Selections.Single(selection => selection.OriginId == secondSource);
        first.Id.Should().NotBe(second.Id);
        first.Count.Should().Be(3);
        second.Count.Should().Be(3);
        view.Stages.Single(stage => stage.Id == "class").Sections
            .SelectMany(section => section.DecisionIds).Should().Contain([first.Id, second.Id]);
        character.RecordChoice(rules, first.Id,
            ["srd521:skill:athletics", "srd521:skill:perception", "srd521:gaming-set:dice"], TestEditAcceptance.Candidate, provider);
        var once = rules.View(character.Build.Composition).Statistics.Single(item => item.Id == "athletics").Value;
        character.RecordChoice(rules, second.Id,
            ["srd521:skill:athletics", "srd521:skill:survival", "srd521:gaming-set:dice"], TestEditAcceptance.Candidate, provider);
        var active = rules.View(character.Build.Composition);
        active.ToolProficiencies.Single(item => item.ElementId == "srd521:gaming-set:dice").Sources.Should().HaveCount(2);
        active.Statistics.Single(item => item.Id == "athletics").Value.Should().Be(once);
        var serialized = JsonSerializer.Serialize((CharacterComposition)character.Build.Composition);
        var reopened = new Ruleset().DeserializePersistedComposition(serialized);
        rules.Validate(reopened);
        rules.View(reopened).Selections.Single(item => item.Id == second.Id).Answers.Should().HaveCount(3);

        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry, 4, []), TestEditAcceptance.Candidate, provider);
        var lowered = rules.View(character.Build.Composition);
        lowered.RetainedAnswers.Where(answer => answer.DecisionId == second.Id)
            .Should().HaveCount(3).And.OnlyContain(answer => answer.State == AnswerState.Dormant);
        lowered.ToolProficiencies.Single(item => item.ElementId == "srd521:gaming-set:dice").Sources.Should().ContainSingle();
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry, 7, []), TestEditAcceptance.Candidate, provider);
        var restored = rules.View(character.Build.Composition);
        restored.ToolProficiencies.Single(item => item.ElementId == "srd521:gaming-set:dice").Sources.Should().HaveCount(2);
        restored.Selections.Single(item => item.Id == second.Id).AnswerStatuses
            .Should().OnlyContain(answer => answer.State == AnswerState.Active);
        var original = (CharacterComposition)character.Build.Composition;
        var facts = BuildRules.Facts(original);
        var advancement = facts.Advancement!;
        var excessChoices = advancement.ClassChoices.Select(choice => choice.GrantPath[1] == "class-level:4"
            ? choice with { Answers = [_skilled, _alert] } : choice).ToArray();
        var excess = new FighterAdvancementFacts(2, advancement.Entries, excessChoices,
            advancement.HitPointGains, advancement.AbilityIncreases);
        var invalid = new CharacterComposition(original.Build,
            new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, excess));
        var suppressed = rules.View(invalid);
        suppressed.Selections.Should().NotContain(item => item.Id == first.Id);
        suppressed.RetainedAnswers.Where(answer => answer.DecisionId == first.Id)
            .Should().HaveCount(3).And.OnlyContain(answer => answer.State == AnswerState.Dormant);
        suppressed.ToolProficiencies.Single(item => item.ElementId == "srd521:gaming-set:dice").Sources.Should().ContainSingle();
        character.RecordChoice(rules, fourth, [_alert], TestEditAcceptance.Candidate, provider);
        var replaced = rules.View(character.Build.Composition);
        replaced.RetainedAnswers.Where(answer => answer.DecisionId == first.Id)
            .Should().HaveCount(3).And.OnlyContain(answer => answer.State == AnswerState.Dormant);
        replaced.ToolProficiencies.Single(item => item.ElementId == "srd521:gaming-set:dice").Sources.Should().ContainSingle();
        character.RecordChoice(rules, fourth, [_skilled], TestEditAcceptance.Candidate, provider);
        rules.View(character.Build.Composition).Selections.Single(item => item.Id == first.Id).AnswerStatuses
            .Should().OnlyContain(answer => answer.State == AnswerState.Active);
    }

    [TestMethod]
    public void ForgedDuplicateAndExcessParentsNeverProduceAnUnqualifiedStatistic()
    {
        var (rules, provider, character, entry) = Fixture();
        character.ChangeAbilityGeneration(rules, "physical-dice", false, TestEditAcceptance.Candidate, provider);
        character.AssignAbilityScores(rules, new Dictionary<string, int> { ["dexterity"] = 12 }, TestEditAcceptance.Candidate, provider);
        const string root = "srd521:character:default";
        const string human = "srd521:species:human";
        character.RecordChoice(rules, $"{root}/species", [human], TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, $"{root}/species/{human}/versatile", [_alert], TestEditAcceptance.Candidate, provider);
        var original = (CharacterComposition)character.Build!.Composition;
        var facts = BuildRules.Facts(original);
        var advancement = facts.Advancement!;
        CharacterComposition WithParents(params FighterAdvancementFacts.ClassChoice[] choices)
        {
            var changed = new FighterAdvancementFacts(2, advancement.Entries, choices,
                advancement.HitPointGains, advancement.AbilityIncreases);
            return new CharacterComposition(original.Build,
                new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                    facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, changed));
        }
        var fourth = new FighterAdvancementFacts.ClassChoice(entry.ToString("D"),
            [_fighter, "class-level:4"], "advancement", [_alert]);
        var duplicate = rules.View(WithParents(fourth));
        duplicate.RetainedAnswers.Single(answer => answer.DecisionId == Selection(entry, 4))
            .State.Should().Be(AnswerState.Invalid);
        duplicate.Entries.Should().NotContain(item => item.Name == "Alert");
        duplicate.Statistics.Single(stat => stat.Id == "initiative").Value.Should().Be(1);
        var excess = rules.View(WithParents(fourth with { Answers = [_alert, _skilled] }));
        excess.Statistics.Single(stat => stat.Id == "initiative").Value.Should().Be(4);
        excess.Entries.Should().ContainSingle(item => item.Name == "Alert");
        var skilledSource = FighterChoiceIdentity.Answer(entry, [_fighter, "class-level:4"], "advancement", _skilled);
        excess.Selections.Should().NotContain(item => item.OriginId == skilledSource);
    }

    private static string Selection(Guid entry, int level)
    {
        return FighterChoiceIdentity.Selection(entry, [_fighter, $"class-level:{level}"], "advancement");
    }

    private static (BuildRules Rules, CharacterAdvancementCapabilityProvider Provider, Character Character, Guid Entry) Fixture()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.2.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.2.0", "srd521:character:default");
        var key = new CharacterCapabilityKey("DND5E5", binding.PackId, binding.PackVersion,
            binding.CharacterElementId, "character-advancement", 1);
        var provider = new CharacterAdvancementCapabilityProvider(key, pack.RawPackSha256,
            pack.Elements[_fighter].Property<FighterAdvancementProperty>()!, pack);
        var rules = new BuildRules(pack, binding);
        var character = Character.Create(Guid.NewGuid(), "Fighter",
            new CharacterBuild(rules, binding, rules.Initialize(binding)));
        character.RecordChoice(rules, "srd521:character:default/class", [_fighter], TestEditAcceptance.Candidate, provider);
        var entry = Guid.Parse(BuildRules.Facts(character.Build!.Composition).Advancement!.Entries.Single().EntryId);
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry, 7,
            Enumerable.Range(2, 6).Select(level => new FighterAdvancementLifecycle.FixedGainIntent(
                level, FighterAdvancementFacts.HitPointGainMethod.Fixed)).ToArray()), TestEditAcceptance.Candidate, provider);
        return (rules, provider, character, entry);
    }
}

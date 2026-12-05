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
public sealed class SuccessorSkilledProductionTests
{
    [TestMethod]
    public void RealHumanSkilledChoiceGrantsMixedProficienciesWithoutStackingAndRestoresIntent()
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
        const string root = "srd521:character:default";
        const string human = "srd521:species:human";
        const string soldier = "srd521:background:soldier";
        const string skilled = "srd521:origin-feat:skilled";
        const string dice = "srd521:gaming-set:dice";
        const string athletics = "srd521:skill:athletics";
        const string perception = "srd521:skill:perception";
        character.RecordChoice(rules, $"{root}/class", ["srd521:class:fighter"], TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, $"{root}/background", [soldier], TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, $"{root}/background/{soldier}/gaming-set", [dice], TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, $"{root}/species", [human], TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, $"{root}/species/{human}/versatile", [skilled], TestEditAcceptance.Candidate, provider);
        var before = rules.View(character.Build!.Composition);
        var training = before.Selections.Single(selection => selection.Id.StartsWith("dnd5e5-p1.", StringComparison.Ordinal));
        training.Count.Should().Be(3);
        training.Options.Select(option => option.Id).Should().Contain([athletics, perception, dice]);
        character.RecordChoice(rules, training.Id, [athletics, perception, dice], TestEditAcceptance.Candidate, provider);
        var after = rules.View(character.Build!.Composition);
        after.Selections.Single(selection => selection.Id == training.Id).AnswerStatuses
            .Should().OnlyContain(answer => answer.State == AnswerState.Active);
        after.Statistics.Single(stat => stat.Id == "athletics").Value
            .Should().Be(before.Statistics.Single(stat => stat.Id == "athletics").Value);
        after.ToolProficiencies.Single(proficiency => proficiency.ElementId == dice).Sources.Should().HaveCount(2);
        var tool = after.ToolProficiencies.Single(proficiency => proficiency.ElementId == dice);
        var displayedTool = after.Entries.Single(entry => entry.Name == tool.Name && entry.Description == "Tool proficiency");
        displayedTool.Sources.Should().Equal(tool.Sources);
        displayedTool.CalculationIssues.Should().BeEmpty();
        var serialized = JsonSerializer.Serialize((CharacterComposition)character.Build.Composition);
        var reopened = new Ruleset().DeserializePersistedComposition(serialized);
        rules.Validate(reopened);
        rules.View(reopened).Selections.Single(selection => selection.Id == training.Id).Answers
            .Should().Equal(athletics, perception, dice);

        character.RecordChoice(rules, $"{root}/species", [], TestEditAcceptance.Candidate, provider);
        var lowered = rules.View(character.Build!.Composition);
        lowered.RetainedAnswers.Where(answer => answer.DecisionId == training.Id)
            .Should().HaveCount(3).And.OnlyContain(answer => answer.State == AnswerState.Dormant);
        lowered.ToolProficiencies.Single(proficiency => proficiency.ElementId == dice).Sources.Should().ContainSingle();
        character.RecordChoice(rules, $"{root}/species", [human], TestEditAcceptance.Candidate, provider);
        var restored = rules.View(character.Build!.Composition);
        restored.Selections.Single(selection => selection.Id == training.Id).Answers
            .Should().Equal(athletics, perception, dice);
        restored.ToolProficiencies.Single(proficiency => proficiency.ElementId == dice).Sources.Should().HaveCount(2);
    }
}

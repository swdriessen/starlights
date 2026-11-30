using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class UnsupportedFeatProjectionTests
{
    [TestMethod]
    public void RetainedUnsupportedFeatIsVisibleAndEligibleButDoesNotContributeOrBecomeComplete()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.1.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default");
        var rules = new BuildRules(pack, binding);
        const string human = "srd521:species:human";
        const string magic = "srd521:origin-feat:magic-initiate";
        var species = $"{binding.CharacterElementId}/species";
        var selectionId = $"{species}/{human}/versatile";
        var composition = (CharacterComposition)rules.RecordChoice(rules.Initialize(binding), species, [human]);
        var current = BuildRules.Facts(composition);
        var choices = current.Choices.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        choices[selectionId] = [magic];
        var retained = new CharacterComposition(composition.Build,
            new BuildFacts(choices, current.Inputs, current.Receipts, current.ArmorId, current.WeaponId,
                current.AbilityGeneration, current.OptionOverrides, current.SourceIds, current.Advancement));

        var view = rules.View(retained);
        var selection = view.Selections.Single(item => item.Id == selectionId);
        selection.CandidateResults.Single(candidate => candidate.Element.Id == magic)
            .Eligibility.State.Should().Be(EligibilityState.Eligible);
        var answer = selection.AnswerStatuses.Should().ContainSingle().Subject;
        answer.AnswerId.Should().Be(magic);
        answer.State.Should().Be(AnswerState.Invalid);
        answer.Reasons.Should().Contain(reason => reason.Code == "feat.dependencies-unavailable");
        view.Entries.Should().NotContain(entry => entry.Name == "Magic Initiate");
        view.SheetReady.Should().BeFalse();
        view.ReadinessIssues.Should().Contain(reason => reason.Code == "feat.dependencies-unavailable");
        BuildRules.Facts(retained).Choices[selectionId].Should().Equal(magic);
    }
}

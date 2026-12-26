using AwesomeAssertions;
using System.Text.Json.Nodes;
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
    public void RetainedUnsupportedFeatRemainsVisibleButDoesNotContributeOrBecomeComplete()
    {
        const string root = "srd521:character:authored-fighter";
        const string feat = "fixture:feat:incomplete";
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json")!;
        var json = JsonNode.Parse(stream)!;
        var elements = json["elements"]!.AsArray();
        elements.Single(element => (string?)element!["id"] == root)!["rules"]!.AsArray()
            .Add(JsonNode.Parse("""{"id":"test-feat","kind":"selection","options":{"ids":["fixture:feat:incomplete"]}}"""));
        elements.Add(JsonNode.Parse("""
            {"id":"fixture:feat:incomplete","name":"Incomplete","type":"general-feat","ruleset":"DND5E5","source":"source:srd-5.2.1",
             "description":"An unsupported benefit.",
             "properties":[{"kind":"feat-definition","category":"general","repeatability":{"kind":"once"},
             "prerequisite":{"kind":"none"},"effects":[]}],
             "rules":[{"id":"bonus","kind":"statistic","target":{"subject":"character","statistic":"incomplete-bonus"},"operation":"increase","value":1}]}
            """));
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(json.ToJsonString()));
        var binding = new CharacterContentBinding(pack.PackId, pack.Version, root);
        var rules = new BuildRules(pack, binding);
        var selectionId = $"{root}/test-feat";
        var composition = (CharacterComposition)rules.Initialize(binding);
        var current = BuildRules.Facts(composition);
        var choices = current.Choices.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        choices[selectionId] = [feat];
        var retained = new CharacterComposition(composition.Build,
            new BuildFacts(choices, current.Inputs, current.Receipts, current.ArmorId, current.WeaponId,
                current.AbilityGeneration, current.OptionOverrides, current.SourceIds));

        var view = rules.View(retained);
        var selection = view.Selections.Single(item => item.Id == selectionId);
        selection.CandidateResults.Single(candidate => candidate.Element.Id == feat)
            .Eligibility.State.Should().Be(EligibilityState.Unresolved);
        var answer = selection.AnswerStatuses.Should().ContainSingle().Subject;
        answer.AnswerId.Should().Be(feat);
        answer.State.Should().Be(AnswerState.Invalid);
        answer.Reasons.Should().Contain(reason => reason.Code == "feat.dependencies-unavailable");
        view.Statistics.Should().NotContain(statistic => statistic.Id == "incomplete-bonus");
        view.SheetReady.Should().BeFalse();
        view.ReadinessIssues.Should().Contain(reason => reason.Code == "feat.dependencies-unavailable");
        BuildRules.Facts(retained).Choices[selectionId].Should().Equal(feat);
    }
}

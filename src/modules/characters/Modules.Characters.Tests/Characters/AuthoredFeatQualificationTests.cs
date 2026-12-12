using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class AuthoredFeatQualificationTests
{
    [TestMethod]
    [DataRow("", "[]")]
    [DataRow("\"benefitsComplete\":false,", "[]")]
    [DataRow("\"benefitsComplete\":true,", "[{\"kind\":\"sense\",\"id\":\"sense\",\"sense\":\"truesight\",\"rangeFeet\":30}]")]
    [DataRow("\"benefitsComplete\":true,", "[{\"kind\":\"ranged-weapon-attack-bonus\",\"id\":\"ranged\",\"value\":2}]")]
    public void IncompleteOrUnsupportedFeatCannotBeSelectedOrGranted(string attestation, string effects)
    {
        // arrange - the incomplete cases include an extra prose-only benefit.
        const string root = "srd521:character:authored-fighter";
        const string feat = "fixture:feat:incomplete";
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json")!;
        var json = JsonNode.Parse(stream)!;
        var elements = json["elements"]!.AsArray();
        var rules = elements.Single(element => (string?)element!["id"] == root)!["rules"]!.AsArray();
        rules.Add(JsonNode.Parse("""{"id":"test-feat","kind":"selection","options":{"ids":["fixture:feat:incomplete"]}}"""));
        elements.Add(JsonNode.Parse("""
            {"id":"fixture:feat:incomplete","name":"Incomplete","type":"general-feat","ruleset":"DND5E5","source":"source:srd-5.2.1",
             "description":"Gain +1 and an additional reminder-only benefit.",
             "properties":[{"kind":"feat-definition","category":"general","repeatability":{"kind":"once"},
             "prerequisite":{"kind":"none"},
            """ + attestation + "\"effects\":" + effects + """
            }],
             "rules":[{"id":"bonus","kind":"statistic","target":{"subject":"character","statistic":"incomplete-bonus"},"operation":"increase","value":1}]}
            """));
        if (attestation.Contains("true", StringComparison.Ordinal))
        {
            elements.Last()!["description"] = "Gain +1 and the declared typed effect.";
        }
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var pack = interpreter.Interpret(reader.Read(json.ToJsonString()));
        var binding = new CharacterContentBinding(pack.PackId, pack.Version, root);
        var build = new BuildRules(pack, binding);
        var composition = build.Initialize(binding);

        // act and assert - neither content identity nor an unsupported typed effect supplies support.
        var candidate = build.View(composition).Selections.Single(selection => selection.Id == $"{root}/test-feat")
            .CandidateResults.Single(item => item.Element.Id == feat);
        candidate.Eligibility.State.Should().Be(EligibilityState.Unresolved);
        candidate.Eligibility.Reasons.Should().Contain(reason => reason.Code == "feat.dependencies-unavailable");
        Action select = () => build.RecordChoice(composition, $"{root}/test-feat", [feat]);
        select.Should().Throw<CharacterDependencyUnavailableException>();

        // act and assert - a direct Grant cannot leak its numeric subset.
        rules.Add(JsonNode.Parse("""{"id":"direct-feat","kind":"grant","target":"fixture:feat:incomplete"}"""));
        var granted = new BuildRules(interpreter.Interpret(reader.Read(json.ToJsonString())), binding);
        var view = granted.View(granted.Initialize(binding));
        view.Occurrences.Should().NotContain(item => item.Element.Id == feat);
        view.Statistics.Should().NotContain(item => item.Id == "incomplete-bonus");
        view.SheetReady.Should().BeFalse();
        view.ReadinessIssues.Should().Contain(reason => reason.Code == "feat.dependencies-unavailable");
    }

    [TestMethod]
    public void AuthoredNumericFeatWithDisplayMetadataIsAvailable()
    {
        const string root = "srd521:character:authored-fighter";
        const string feat = "fixture:feat:descriptive-numeric";
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json")!;
        var json = JsonNode.Parse(stream)!;
        var elements = json["elements"]!.AsArray();
        elements.Single(element => (string?)element!["id"] == root)!["rules"]!.AsArray()
            .Add(JsonNode.Parse("""{"id":"descriptive-feat","kind":"selection","options":{"ids":["fixture:feat:descriptive-numeric"]}}"""));
        elements.Add(JsonNode.Parse("""
            {"id":"fixture:feat:descriptive-numeric","name":"Steady","type":"general-feat","ruleset":"DND5E5","source":"source:srd-5.2.1",
             "description":"Your training grants a +1 training bonus.",
             "sheet":{"entries":[{"id":"training","description":"Training bonus: +1."}]},
             "properties":[{"kind":"feat-definition","category":"general","repeatability":{"kind":"once"},
             "prerequisite":{"kind":"none"},"benefitsComplete":true,"effects":[]}],
             "rules":[{"id":"bonus","kind":"statistic","target":{"subject":"character","statistic":"training-bonus"},"operation":"increase","value":1}]}
            """));
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(json.ToJsonString()));
        var binding = new CharacterContentBinding(pack.PackId, pack.Version, root);
        var build = new BuildRules(pack, binding);
        var composition = build.Initialize(binding);
        var decision = $"{root}/descriptive-feat";

        build.View(composition).Selections.Single(selection => selection.Id == decision).CandidateResults
            .Single(candidate => candidate.Element.Id == feat).Eligibility.State.Should().Be(EligibilityState.Eligible);
        composition = build.RecordChoice(composition, decision, [feat]);
        var view = build.View(composition);
        view.Statistics.Should().ContainSingle(statistic => statistic.Id == "training-bonus" && statistic.Value == 1);
        view.Occurrences.Single(occurrence => occurrence.Element.Id == feat).Element.Description
            .Should().Be("Your training grants a +1 training bonus.");
        view.Entries.Should().Contain(entry => entry.Description == "Training bonus: +1.");
    }

    [TestMethod]
    public void AuthoredFeatUsesIndependentFeatureAndRejectsUnsupportedEffectsAndRepeats()
    {
        // arrange - test-only additions to the authored pack, not published content.
        const string root = "srd521:character:authored-fighter";
        const string provider = "fixture:feature:provider";
        const string feat = "fixture:feat:qualified";
        const string sibling = "fixture:feat:sibling";
        const string repeatable = "fixture:feat:repeatable";
        const string unsupported = "fixture:feat:unsupported";
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json")!;
        var json = JsonNode.Parse(stream)!;
        var elements = json["elements"]!.AsArray();
        var rootElement = elements.Single(element => (string?)element!["id"] == root)!;
        var rules = rootElement["rules"]!.AsArray();
        rules.Add(JsonNode.Parse("""{"id":"qualifier","kind":"selection","options":{"ids":["fixture:feature:provider"]}}"""));
        rules.Add(JsonNode.Parse("""{"id":"feats","kind":"selection","count":2,"options":{"ids":["fixture:feat:qualified","fixture:feat:sibling","fixture:feat:unsupported"]}}"""));
        rules.Add(JsonNode.Parse("""{"id":"other-feat","kind":"selection","options":{"ids":["fixture:feat:qualified"]}}"""));
        rules.Add(JsonNode.Parse("""{"id":"repeat-one","kind":"selection","options":{"ids":["fixture:feat:repeatable"]}}"""));
        rules.Add(JsonNode.Parse("""{"id":"repeat-two","kind":"selection","options":{"ids":["fixture:feat:repeatable"]}}"""));
        elements.Add(JsonNode.Parse("""{"id":"fixture:feature:qualifier","name":"Qualifier","type":"feature","ruleset":"DND5E5","source":"source:srd-5.2.1","rules":[]}"""));
        elements.Add(JsonNode.Parse("""{"id":"fixture:feature:provider","name":"Provider","type":"feature","ruleset":"DND5E5","source":"source:srd-5.2.1","rules":[{"id":"qualifier","kind":"grant","target":"fixture:feature:qualifier"}]}"""));
        elements.Add(JsonNode.Parse("""
            {"id":"fixture:feat:repeatable","name":"Repeatable","type":"general-feat","ruleset":"DND5E5","source":"source:srd-5.2.1",
             "properties":[{"kind":"feat-definition","category":"general","repeatability":{"kind":"repeatable"},
             "prerequisite":{"kind":"none"},"benefitsComplete":true,"effects":[]}],
             "rules":[{"id":"bonus","kind":"statistic","target":{"subject":"character","statistic":"repeat-bonus"},"operation":"increase","value":1}]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"fixture:feat:sibling","name":"Sibling","type":"general-feat","ruleset":"DND5E5","source":"source:srd-5.2.1",
             "properties":[{"kind":"feat-definition","category":"general","repeatability":{"kind":"once"},
             "prerequisite":{"kind":"none"},"benefitsComplete":true,"effects":[]}],
             "rules":[{"id":"qualifier","kind":"grant","target":"fixture:feature:qualifier"},
             {"id":"bonus","kind":"statistic","target":{"subject":"character","statistic":"sibling-bonus"},"operation":"increase","value":1}]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"fixture:feat:qualified","name":"Qualified","type":"general-feat","ruleset":"DND5E5","source":"source:srd-5.2.1",
             "properties":[{"kind":"feat-definition","category":"general","repeatability":{"kind":"once"},
             "prerequisite":{"kind":"feature","elementId":"fixture:feature:qualifier"},"benefitsComplete":true,"effects":[]}],
             "rules":[{"id":"self-qualifier","kind":"grant","target":"fixture:feature:qualifier"},
             {"id":"bonus","kind":"statistic","target":{"subject":"character","statistic":"fixture-bonus"},"operation":"increase","value":1}]}
            """));
        elements.Add(JsonNode.Parse("""
            {"id":"fixture:feat:unsupported","name":"Unsupported","type":"general-feat","ruleset":"DND5E5","source":"source:srd-5.2.1",
             "properties":[{"kind":"feat-definition","category":"general","repeatability":{"kind":"once"},
             "prerequisite":{"kind":"none"},"benefitsComplete":true,"effects":[{"kind":"sense","id":"sense","sense":"truesight","rangeFeet":30}]}],
             "rules":[{"id":"qualifier","kind":"grant","target":"fixture:feature:qualifier"},
             {"id":"bonus","kind":"statistic","target":{"subject":"character","statistic":"unsupported-bonus"},"operation":"increase","value":10}]}
            """));
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(json.ToJsonString()));
        var binding = new CharacterContentBinding(pack.PackId, pack.Version, root);
        var build = new BuildRules(pack, binding);
        var composition = build.Initialize(binding);
        var feats = $"{root}/feats";
        var qualifier = $"{root}/qualifier";
        var other = $"{root}/other-feat";

        // act and assert - absence is unresolved, not false; a candidate cannot grant its own prerequisite.
        var initial = build.View(composition);
        initial.Selections.Single(selection => selection.Id == feats).CandidateResults
            .Single(candidate => candidate.Element.Id == feat).Eligibility.State.Should().Be(EligibilityState.Unresolved);
        initial.Selections.Single(selection => selection.Id == feats).CandidateResults
            .Single(candidate => candidate.Element.Id == unsupported).Eligibility.Reasons
            .Should().ContainSingle(reason => reason.Code == "feat.dependencies-unavailable");
        Action self = () => build.RecordChoice(composition, feats, [feat]);
        self.Should().Throw<ArgumentException>();
        var saved = (CharacterComposition)composition;
        var facts = BuildRules.Facts(saved);
        var forgedChoices = facts.Choices.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        forgedChoices[feats] = [feat, unsupported];
        var forged = new CharacterComposition(saved.Build, new BuildFacts(forgedChoices, facts.Inputs,
            facts.Receipts, facts.ArmorId, facts.WeaponId, facts.AbilityGeneration, facts.OptionOverrides,
            facts.SourceIds) { AuthoredAdvancement = facts.AuthoredAdvancement });
        var rejected = build.View(forged);
        rejected.Occurrences.Should().NotContain(item => item.Element.Id == feat || item.Element.Id == unsupported
            || item.Element.Id == "fixture:feature:qualifier");
        rejected.Selections.Single(selection => selection.Id == feats).AnswerStatuses
            .Should().OnlyContain(answer => answer.State == AnswerState.Invalid);

        // A forged, unsupported sibling must not qualify a new choice at edit time.
        forgedChoices[feats] = [unsupported];
        var unsupportedProvider = new CharacterComposition(saved.Build, new BuildFacts(forgedChoices, facts.Inputs,
            facts.Receipts, facts.ArmorId, facts.WeaponId, facts.AbilityGeneration, facts.OptionOverrides,
            facts.SourceIds) { AuthoredAdvancement = facts.AuthoredAdvancement });
        Action forgedProvider = () => build.RecordChoice(unsupportedProvider, other, [feat]);
        forgedProvider.Should().Throw<ArgumentException>();

        // A retained supported sibling really can independently qualify the candidate.
        var siblingComposition = build.RecordChoice(composition, feats, [sibling]);
        siblingComposition = build.RecordChoice(siblingComposition, feats, [sibling, feat]);
        build.View(siblingComposition).Selections.Single(selection => selection.Id == feats).AnswerStatuses
            .Should().OnlyContain(answer => answer.State == AnswerState.Active);

        // act and assert - a separately selected occurrence makes the feat eligible.
        composition = build.RecordChoice(composition, qualifier, [provider]);
        build.View(composition).Selections.Single(selection => selection.Id == feats).CandidateResults
            .Single(candidate => candidate.Element.Id == feat).Eligibility.State.Should().Be(EligibilityState.Eligible);
        composition = build.RecordChoice(composition, feats, [feat]);
        var applied = build.View(composition);
        applied.Selections.Single(selection => selection.Id == feats).AnswerStatuses
            .Single(answer => answer.AnswerId == feat).State.Should().Be(AnswerState.Active);
        applied.Selections.Single(selection => selection.Id == feats).CandidateResults
            .Single(candidate => candidate.Element.Id == feat).Eligibility.State.Should().Be(EligibilityState.Eligible);
        applied.Selections.Single(selection => selection.Id == other).CandidateResults
            .Single(candidate => candidate.Element.Id == feat).Eligibility.State.Should().Be(EligibilityState.Unmet);
        Action repeat = () => build.RecordChoice(composition, other, [feat]);
        repeat.Should().Throw<ArgumentException>();
        Action unsupportedChoice = () => build.RecordChoice(composition, feats, [feat, unsupported]);
        unsupportedChoice.Should().Throw<CharacterDependencyUnavailableException>();
        build.View(composition).Occurrences.Should().NotContain(item => item.Element.Id == unsupported);
        composition = build.RecordChoice(composition, feats, [feat, sibling]);
        var multi = build.View(composition);
        multi.Selections.Single(selection => selection.Id == feats).AnswerStatuses
            .Should().OnlyContain(answer => answer.State == AnswerState.Active);
        multi.Selections.Single(selection => selection.Id == feats).CandidateResults
            .Single(candidate => candidate.Element.Id == feat).Eligibility.State.Should().Be(EligibilityState.Eligible);
        composition = build.RecordChoice(composition, $"{root}/repeat-one", [repeatable]);
        composition = build.RecordChoice(composition, $"{root}/repeat-two", [repeatable]);
        var repeated = build.View(composition);
        repeated.Occurrences.Count(item => item.Element.Id == repeatable).Should().Be(2);
        repeated.Statistics.Single(statistic => statistic.Id == "repeat-bonus").Value.Should().Be(2);
        composition = build.RecordChoice(composition, $"{root}/repeat-one", []);
        var remaining = build.View(composition);
        remaining.Occurrences.Count(item => item.Element.Id == repeatable).Should().Be(1);
        remaining.Statistics.Single(statistic => statistic.Id == "repeat-bonus").Value.Should().Be(1);
        remaining.Selections.Single(selection => selection.Id == $"{root}/repeat-two").Answers
            .Should().ContainSingle().Which.Should().Be(repeatable);

        // A direct Grant must not apply the supported-looking subset of an unsupported feat.
        rules.Add(JsonNode.Parse("""{"id":"unsupported-grant","kind":"grant","target":"fixture:feat:unsupported"}"""));
        var grantedPack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(json.ToJsonString()));
        var grantedRules = new BuildRules(grantedPack, binding);
        var granted = grantedRules.View(grantedRules.Initialize(binding));
        granted.Statistics.Should().NotContain(statistic => statistic.Id == "unsupported-bonus");
        granted.Occurrences.Should().NotContain(item => item.Element.Id == "fixture:feature:qualifier");
        granted.SheetReady.Should().BeFalse();
        granted.ReadinessIssues.Should().Contain(reason => reason.Code == "feat.dependencies-unavailable");
        granted.Selections.Single(selection => selection.Id == other).CandidateResults
            .Single(candidate => candidate.Element.Id == feat).Eligibility.State.Should().Be(EligibilityState.Unresolved);
        Action grantedProvider = () => grantedRules.RecordChoice(grantedRules.Initialize(binding), other, [feat]);
        grantedProvider.Should().Throw<ArgumentException>();
    }
}

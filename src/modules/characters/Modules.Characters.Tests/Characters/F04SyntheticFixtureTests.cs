using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class F04SyntheticFixtureTests
{
    private const string _resourceName = "Starlights.Modules.Characters.Tests.Fixtures.f04-synthetic.json";
    private const string _rootId = "fixture:character:root";
    private static readonly CharacterContentBinding _binding = new("fixture-f04", "1.0.0", _rootId);

    [TestMethod]
    public void EmbeddedFixture_UsesReviewedIdentityAndIsIsolatedToTheTestAssembly()
    {
        var (catalog, interpreter) = CreateCatalog();
        catalog.AddEmbeddedPack(typeof(F04SyntheticFixtureTests).Assembly, _resourceName);

        catalog.AvailableOptions.Should().ContainSingle()
            .Which.Content.Should().Be(_binding);
        var document = catalog.GetContentPackDocument(_binding);
        document.Format.Should().Be("starlights-content/1");
        document.Name.Should().Be("F04 Synthetic Fixture");
        document.Licence.Should().Be("test-only");
        document.Attribution.Should().Be("Original synthetic non-gameplay fixture; not SRD content.");
        document.RulesetId.Should().Be("DND5E5");
        document.Sources.Select(source => (source.Id, source.Name))
            .Should().Equal(("source:one", "Fixture Source One"), ("source:two", "Fixture Source Two"));
        document.Elements.Values.Should().OnlyContain(element => element.SourceId != null);
        interpreter.Interpret(document).Elements.Keys.Should().Contain(_rootId);

        typeof(F04SyntheticFixtureTests).Assembly.GetManifestResourceNames()
            .Should().Contain(_resourceName);
        typeof(Ruleset).Assembly.GetManifestResourceNames()
            .Should().NotContain(name => name.Contains("f04-synthetic", StringComparison.OrdinalIgnoreCase));
    }

    [TestMethod]
    public void FixtureEligibilityAndSourceFiltering_PreserveRequiredGrantAndPreviewFacts()
    {
        var (catalog, interpreter) = CreateEmbeddedCatalog();
        var rules = CreateRules(catalog, interpreter);
        var composition = Assign(rules, Initialize(rules, _binding), ("a", 12));
        var before = BuildRules.Facts(composition);
        var initial = rules.View(composition);
        var browse = initial.Selections.Single(selection => selection.Id == $"{_rootId}/browse");

        browse.CandidateResults.Select(candidate => candidate.Element.Name)
            .Should().Equal("Silverleaf", "Silverglass", "Copper", "Azure");
        var silverleaf = browse.CandidateResults[0];
        silverleaf.Element.SourceId.Should().Be("source:one");
        silverleaf.Element.Description.Should().Be("A silver leaf for the fixture.");
        silverleaf.Eligibility.State.Should().Be(EligibilityState.Eligible);
        silverleaf.Eligibility.Reasons.Should().BeEmpty();
        browse.CandidateResults[1].Eligibility.State.Should().Be(EligibilityState.Eligible);
        browse.CandidateResults[2].Eligibility.State.Should().Be(EligibilityState.Unmet);
        browse.CandidateResults[2].Eligibility.Reasons.Single().Code.Should().Be("requirement.unmet");
        var unresolved = browse.CandidateResults[3].Eligibility;
        unresolved.State.Should().Be(EligibilityState.Unresolved);
        unresolved.Reasons.Single().Code.Should().Be("requirement.input-missing");
        unresolved.Reasons.Single().Subject.Should().Be(new DiagnosticSubject("ability-input", "b", null));
        initial.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(7);
        BuildRules.Facts(composition).Choices.Should().BeEquivalentTo(before.Choices);
        BuildRules.Facts(composition).Inputs.Should().BeEquivalentTo(before.Inputs);
        BuildRules.Facts(composition).Receipts.Should().BeEquivalentTo(before.Receipts);

        composition = rules.SetSourceRestrictions(composition, ["source:one"]);
        var filtered = rules.View(composition);
        filtered.Selections.Single(selection => selection.Id == $"{_rootId}/browse")
            .CandidateResults.Select(candidate => candidate.Element.Name)
            .Should().Equal("Silverleaf", "Copper");
        filtered.Sources.Single(source => source.Id == "source:two").Selected.Should().BeFalse();
        filtered.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(7);

        composition = rules.SetSourceRestrictions(composition, ["source:one", "source:two"]);
        composition = rules.RecordChoice(composition, $"{_rootId}/browse", ["fixture:candidate:silverleaf"]);
        rules.View(composition).Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(8);

        composition = Assign(rules, composition, ("a", 8));
        var invalid = rules.View(composition);
        var invalidBrowse = invalid.Selections.Single(selection => selection.Id == $"{_rootId}/browse");
        invalidBrowse.Answers.Should().Equal("fixture:candidate:silverleaf");
        invalidBrowse.AnswerStatuses.Should().ContainSingle(answer => answer.State == AnswerState.Invalid
            && answer.AnswerId == "fixture:candidate:silverleaf"
            && answer.Reasons.Single().Code == "requirement.unmet");
        invalid.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(7);
        invalid.BuildComplete.Should().BeFalse();

        composition = Assign(rules, composition, ("a", 12));
        var restored = rules.View(composition);
        restored.Selections.Single(selection => selection.Id == $"{_rootId}/browse")
            .AnswerStatuses.Should().ContainSingle(answer => answer.State == AnswerState.Active
                && answer.AnswerId == "fixture:candidate:silverleaf");
        restored.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(8);
    }

    [TestMethod]
    public void FixtureOriginAlphaAndBeta_RetainDistinctAnswersAtTheirOriginalPaths()
    {
        var (catalog, interpreter) = CreateEmbeddedCatalog();
        var rules = CreateRules(catalog, interpreter);
        var composition = AssignAll(rules, Initialize(rules, _binding));
        var originDecision = $"{_rootId}/origin";
        composition = rules.RecordChoice(composition, originDecision, ["fixture:origin:alpha"]);
        var alphaDecision = $"{originDecision}/fixture:origin:alpha/detail";
        composition = rules.RecordChoice(composition, alphaDecision, ["fixture:answer:alpha"]);
        rules.View(composition).Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(23);

        composition = rules.RecordChoice(composition, originDecision, ["fixture:origin:beta"]);
        var betaView = rules.View(composition);
        betaView.RetainedAnswers.Should().ContainSingle(answer => answer.DecisionId == alphaDecision
            && answer.AnswerId == "fixture:answer:alpha" && answer.State == AnswerState.Dormant);
        betaView.Selections.Should().NotContain(selection => selection.Id == alphaDecision);
        var betaDecision = $"{originDecision}/fixture:origin:beta/detail";
        composition = rules.RecordChoice(composition, betaDecision, ["fixture:answer:beta"]);
        rules.View(composition).Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(39);

        composition = rules.RecordChoice(composition, originDecision, ["fixture:origin:alpha"]);
        var restored = rules.View(composition);
        restored.RetainedAnswers.Should().ContainSingle(answer => answer.DecisionId == alphaDecision
            && answer.AnswerId == "fixture:answer:alpha" && answer.State == AnswerState.Active);
        restored.RetainedAnswers.Should().ContainSingle(answer => answer.DecisionId == betaDecision
            && answer.AnswerId == "fixture:answer:beta" && answer.State == AnswerState.Dormant);
        restored.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(23);
    }

    [TestMethod]
    public void FixtureCharacterOptions_ApplyDefaultsAndKeepIndependentGrantWhenOptionIsDisabled()
    {
        var (catalog, interpreter) = CreateEmbeddedCatalog();
        var rules = CreateRules(catalog, interpreter);
        var composition = AssignAll(rules, Initialize(rules, _binding));
        var options = rules.View(composition).CharacterOptionGroups.Should().ContainSingle().Which;
        options.Id.Should().Be("general");
        options.Offers.Single(offer => offer.Id == "extra").EffectiveEnabled.Should().BeTrue();
        options.Offers.Single(offer => offer.Id == "extra").DefaultSource.Should().Be("offer");
        options.Offers.Single(offer => offer.Id == "default-on").EffectiveEnabled.Should().BeTrue();
        options.Offers.Single(offer => offer.Id == "default-on").DefaultSource.Should().Be("element");
        options.Offers.Single(offer => offer.Id == "default-off").EffectiveEnabled.Should().BeFalse();
        options.Offers.Single(offer => offer.Id == "default-off").DefaultSource.Should().Be("implicit");

        composition = rules.RecordChoice(composition, $"{_rootId}/independent", ["fixture:switch:grant"]);
        var optionDecision = $"{_rootId}/option/extra/detail";
        composition = rules.RecordChoice(composition, optionDecision, ["fixture:answer:extra"]);
        rules.View(composition).Selections.Should()
            .Contain(selection => selection.Id == $"{_rootId}/independent/fixture:switch:grant/extra/detail");

        composition = rules.SetCharacterOptionOverride(composition, "extra", false);
        var disabled = rules.View(composition);
        disabled.Selections.Should().NotContain(selection => selection.Id == optionDecision);
        disabled.Selections.Should()
            .Contain(selection => selection.Id == $"{_rootId}/independent/fixture:switch:grant/extra/detail");
        disabled.RetainedAnswers.Should().ContainSingle(answer => answer.DecisionId == optionDecision
            && answer.AnswerId == "fixture:answer:extra" && answer.State == AnswerState.Dormant);
        disabled.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(7);

        composition = rules.SetCharacterOptionOverride(composition, "extra", null);
        var restored = rules.View(composition);
        restored.CharacterOptionGroups.Single().Offers.Single(offer => offer.Id == "extra")
            .EffectiveEnabled.Should().BeTrue();
        restored.RetainedAnswers.Should().ContainSingle(answer => answer.DecisionId == optionDecision
            && answer.AnswerId == "fixture:answer:extra" && answer.State == AnswerState.Active);
        restored.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(71);
    }

    [TestMethod]
    public void CycleFixtureVariant_ReportsCycleForAzureWithoutMutatingProbeStatistics()
    {
        var baseJson = ReadEmbeddedFixture();
        var pack = JsonNode.Parse(baseJson)!.AsObject();
        pack["id"] = "fixture-f04-cycle";
        var elements = pack["elements"]!.AsArray();
        var root = elements.Single(element => element?["id"]?.GetValue<string>() == _rootId)!.AsObject();
        root["rules"]!.AsArray().Add(JsonNode.Parse(
            """{"id":"cycle","kind":"statistic","target":{"subject":"character","statistic":"probe.cycle"},"operation":"increase","value":"probe.cycle"}"""));
        var azure = elements.Single(element =>
            element?["id"]?.GetValue<string>() == "fixture:candidate:unresolved")!.AsObject();
        azure["requirement"] = JsonNode.Parse(
            """{"subject":"character","statistic":"probe.cycle","atLeast":1}""");

        var (catalog, interpreter) = CreateCatalog();
        catalog.AddPack(pack.ToJsonString());
        var cycleBinding = new CharacterContentBinding("fixture-f04-cycle", "1.0.0", _rootId);
        var cycleDocument = catalog.GetContentPackDocument(cycleBinding);
        cycleDocument.Sources.Select(source => source.Id).Should().Equal("source:one", "source:two");
        var rules = new BuildRules(interpreter.Interpret(cycleDocument), cycleBinding);
        var composition = Assign(rules, Initialize(rules, cycleBinding), ("a", 12));
        var view = rules.View(composition);
        var browse = view.Selections.Single(selection => selection.Id == $"{_rootId}/browse");

        var azureEvaluation = browse.CandidateResults.Single(candidate =>
            candidate.Element.Id == "fixture:candidate:unresolved").Eligibility;
        azureEvaluation.State.Should().Be(EligibilityState.Unresolved);
        azureEvaluation.Reasons.Single().Code.Should().Be("requirement.cycle");
        azureEvaluation.Reasons.Single().Dependencies.Should()
            .ContainSingle().Which.Should().Be(new DiagnosticSubject("statistic", "probe.cycle", null));
        view.Statistics.Single(statistic => statistic.Id == "probe.cycle").Value.Should().BeNull();
        view.ReadinessIssues.Should().ContainSingle(issue => issue.Code == "calculation.cycle"
            && issue.Dependencies.Any(subject => subject.Id == "probe.cycle"));
        view.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(7);
    }

    private static (CharacterContentCatalog Catalog, ContentPackInterpreter Interpreter) CreateEmbeddedCatalog()
    {
        var (catalog, interpreter) = CreateCatalog();
        catalog.AddEmbeddedPack(typeof(F04SyntheticFixtureTests).Assembly, _resourceName);
        return (catalog, interpreter);
    }

    private static (CharacterContentCatalog Catalog, ContentPackInterpreter Interpreter) CreateCatalog()
    {
        var interpreter = new ContentPackInterpreter();
        var contentRulesets = new RulesetContentRegistry([interpreter]);
        var characterRulesets = new CharacterRulesets([new Ruleset()]);
        var registration = new CharacterContentRegistration<ContentPack>(
            [interpreter], contentRulesets, characterRulesets);
        var catalog = new CharacterContentCatalog(new(contentRulesets), contentRulesets,
            characterRulesets, [registration], ContentTestServices.Create(interpreter));
        return (catalog, interpreter);
    }

    private static BuildRules CreateRules(CharacterContentCatalog catalog, ContentPackInterpreter interpreter)
    {
        return new(interpreter.Interpret(catalog.GetContentPackDocument(_binding)), _binding);
    }

    private static ICharacterComposition Initialize(BuildRules rules, CharacterContentBinding binding)
    {
        return rules.ChangeAbilityGeneration(rules.Initialize(binding), "physical-dice", false);
    }

    private static string ReadEmbeddedFixture()
    {
        using var stream = typeof(F04SyntheticFixtureTests).Assembly.GetManifestResourceStream(_resourceName)
            ?? throw new InvalidOperationException("The test-only F04 fixture resource is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static ICharacterComposition Assign(BuildRules rules, ICharacterComposition composition,
        params (string Ability, int Input)[] inputs)
    {
        return rules.AssignAbilities(composition,
            inputs.ToDictionary(input => input.Ability, input => input.Input, StringComparer.Ordinal));
    }

    private static ICharacterComposition AssignAll(BuildRules rules, ICharacterComposition composition)
    {
        return Assign(rules, composition, ("a", 12), ("b", 12), ("c", 12), ("d", 12), ("e", 12), ("dexterity", 12));
    }
}

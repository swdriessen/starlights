using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Progression;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class BuildEvaluationTests
{
    private const string _rootId = "fixture:character:root";
    private static readonly CharacterContentBinding _binding = new("fixture-f04", "1.0.0", _rootId);

    [TestMethod]
    public void DuplicateRetryReplaysEnabledRootOffersInRegularSnapshots()
    {
        var node = JsonNode.Parse(_syntheticPack)!;
        var root = node["elements"]!.AsArray().Single(element => element!["id"]!.GetValue<string>() == _rootId)!;
        root["rules"]!.AsArray().Add(JsonNode.Parse(
            """{"id":"duplicate","kind":"selection","options":{"ids":["fixture:feature:required"]}}"""));
        var interpreter = new ContentPackInterpreter();
        var document = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(node.ToJsonString());
        var pack = interpreter.Interpret(document);
        var rules = new BuildRules(pack, _binding);
        var choices = new Dictionary<string, IReadOnlyList<string>>
        {
            [$"{_rootId}/duplicate"] = ["fixture:feature:required"],
            ["srd521:character:default/class"] = ["srd521:class:fighter"]
        };
        var facts = new BuildFacts(choices, new Dictionary<string, int>(), [], null, null,
            sourceIds: ["source:one", "source:two"]);
        var graph = new BuildOccurrenceGraph(pack,
            BuildEvaluationIntent.FromCompositionFacts(facts, ["source:one", "source:two"]),
            null, _ => false, _ => false);
        graph.Apply(_rootId, _rootId, 0);
        var origin = graph.DecisionOrigins[$"{_rootId}/duplicate"];
        Action duplicate = () => graph.RegisterDecision($"{_rootId}/duplicate", origin.Owner, origin.LocalId);
        duplicate.Should().Throw<InvalidOperationException>();
        Action absent = () => graph.RegisterDecision("missing", OccurrenceKey.Root("absent"), "missing");
        absent.Should().Throw<InvalidOperationException>();
        var composition = new CharacterComposition(new("awaiting-choices"), facts);
        var regular = (BuildView)typeof(BuildRules).GetMethod("EvaluateCore",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(rules, [composition, facts, null])!;
        regular.Occurrences.Should().NotContain(item => item.Path == $"{_rootId}/duplicate/fixture:feature:required");
        regular.DecisionOrigins.Should().ContainKey($"{_rootId}/option/extra/detail");
        regular.Selections.Should().Contain(item => item.Id == $"{_rootId}/option/extra/detail");
    }

    [TestMethod]
    public void CandidateEligibilityPreview_IsIndependentAndReportsUnmetAndUnresolvedReasons()
    {
        var (rules, composition) = NewBuild(includeCycle: false);
        composition = Assign(rules, composition, ("a", 12));
        var originalFacts = BuildRules.Facts(composition);
        var before = rules.View(composition);
        var browse = before.Selections.Single(selection => selection.Id == $"{_rootId}/browse");

        browse.CandidateResults.Select(candidate => candidate.Element.Name)
            .Should().Equal("Silverleaf", "Silverglass", "Copper", "Azure");
        browse.CandidateResults[0].Eligibility.State.Should().Be(EligibilityState.Eligible);
        browse.CandidateResults[0].Eligibility.Reasons.Should().BeEmpty();
        browse.CandidateResults[1].Eligibility.State.Should().Be(EligibilityState.Eligible);
        browse.CandidateResults[2].Eligibility.State.Should().Be(EligibilityState.Unmet);
        browse.CandidateResults[2].Eligibility.Reasons.Single().Code.Should().Be("requirement.unmet");
        browse.CandidateResults[3].Eligibility.State.Should().Be(EligibilityState.Unresolved);
        browse.CandidateResults[3].Eligibility.Reasons.Single().Code.Should().Be("requirement.input-missing");
        browse.CandidateResults[3].Eligibility.Reasons.Single().Subject
            .Should().Be(new DiagnosticSubject("ability-input", "b", null));
        before.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(7);

        var after = rules.View(composition);
        after.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(7);
        BuildRules.Facts(composition).Choices.Should().BeEquivalentTo(originalFacts.Choices);
        BuildRules.Facts(composition).Receipts.Should().BeEquivalentTo(originalFacts.Receipts);
        after.BuildComplete.Should().BeFalse();
    }

    [TestMethod]
    public void AbilityRollTotals_SurviveMethodSwitchesSerializationAndRehydration()
    {
        var (rules, composition) = NewBuild(includeCycle: false);
        var applicationRolls = rules.ChangeAbilityGeneration(composition, "application-rolls", false);
        var expectedRolls = BuildRules.Facts(applicationRolls).AbilityGeneration.Rolls
            .Select(roll => (Dice: roll.Dice.ToArray(), roll.Total)).ToArray();
        expectedRolls.Should().HaveCount(6);

        var pointBuy = rules.ChangeAbilityGeneration(applicationRolls, "point-buy", false);
        BuildRules.Facts(pointBuy).AbilityGeneration.Method.Should().Be("point-buy");
        var retainedRolls = BuildRules.Facts(pointBuy).AbilityGeneration.Rolls;
        retainedRolls.Should().HaveCount(expectedRolls.Length);
        for (var index = 0; index < expectedRolls.Length; index++)
        {
            retainedRolls[index].Dice.Should().Equal(expectedRolls[index].Dice);
            retainedRolls[index].Total.Should().Be(expectedRolls[index].Total);
        }

        var switchedBack = rules.ChangeAbilityGeneration(pointBuy, "application-rolls", false);
        var serialized = JsonSerializer.Serialize(switchedBack, switchedBack.GetType());
        var persistedRolls = JsonNode.Parse(serialized)!["Facts"]!["AbilityGeneration"]!["Rolls"]!.AsArray();
        persistedRolls.Should().HaveCount(expectedRolls.Length);
        for (var index = 0; index < expectedRolls.Length; index++)
        {
            persistedRolls[index]!["Dice"]!.AsArray().Select(die => die!.GetValue<int>())
                .Should().Equal(expectedRolls[index].Dice);
            persistedRolls[index]!["Total"]!.GetValue<int>().Should().Be(expectedRolls[index].Total);
        }

        var rehydrated = JsonSerializer.Deserialize<CharacterComposition>(serialized)!;
        var rehydratedFacts = BuildRules.Facts(rehydrated);
        rehydratedFacts.AbilityGeneration.Method.Should().Be("application-rolls");
        rehydratedFacts.Inputs.Should().BeEquivalentTo(BuildRules.Facts(switchedBack).Inputs);
        for (var index = 0; index < expectedRolls.Length; index++)
        {
            rehydratedFacts.AbilityGeneration.Rolls[index].Dice.Should().Equal(expectedRolls[index].Dice);
            rehydratedFacts.AbilityGeneration.Rolls[index].Total.Should().Be(expectedRolls[index].Total);
        }

        var serializedAgain = JsonSerializer.Serialize(rehydrated, rehydrated.GetType());
        JsonNode.DeepEquals(JsonNode.Parse(serialized), JsonNode.Parse(serializedAgain)).Should().BeTrue();
    }

    [TestMethod]
    public void CandidateQualification_ExcludesCandidateSelfAndSupportsAdditionalChoices()
    {
        var (selfRules, selfComposition) = NewBuild(includeCycle: false, includeSelfQualifying: true);
        selfComposition = Assign(selfRules, selfComposition, ("a", 12));
        var selfBrowse = selfRules.View(selfComposition).Selections.Single(selection => selection.Id == $"{_rootId}/browse");
        selfBrowse.CandidateResults.Single(candidate => candidate.Element.Id == "fixture:candidate:self")
            .Eligibility.Reasons.Single().Code.Should().Be("requirement.unmet");
        var selfRejected = () => selfRules.RecordChoice(selfComposition, selfBrowse.Id, ["fixture:candidate:self"]);
        selfRejected.Should().Throw<ArgumentException>();

        var (rules, composition) = NewBuild(includeCycle: false, additionalPreview: true, browseCount: 2);
        composition = Assign(rules, composition, ("a", 12));
        var browseId = $"{_rootId}/browse";
        rules.View(composition).Selections.Single(selection => selection.Id == browseId)
            .CandidateResults.Single(candidate => candidate.Element.Id == "fixture:candidate:silverglass")
            .Eligibility.State.Should().Be(EligibilityState.Unmet);

        composition = rules.RecordChoice(composition, browseId, ["fixture:candidate:silverleaf"]);
        rules.View(composition).Selections.Single(selection => selection.Id == browseId)
            .CandidateResults.Single(candidate => candidate.Element.Id == "fixture:candidate:silverglass")
            .Eligibility.State.Should().Be(EligibilityState.Eligible);
        composition = rules.RecordChoice(composition, browseId,
            ["fixture:candidate:silverleaf", "fixture:candidate:silverglass"]);
        var complete = rules.View(composition);
        complete.Selections.Single(selection => selection.Id == browseId).AnswerStatuses
            .Should().OnlyContain(answer => answer.State == AnswerState.Active);
        complete.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(10);

        var excess = () => rules.RecordChoice(composition, browseId,
            ["fixture:candidate:silverleaf", "fixture:candidate:silverglass", "fixture:candidate:unmet"]);
        excess.Should().Throw<ArgumentException>();
    }

    [TestMethod]
    public void SourceRestrictions_HideOptionalCandidatesButKeepRequiredGrantAndRejectUnknownSources()
    {
        var (rules, composition) = NewBuild(includeCycle: false);
        composition = Assign(rules, composition, ("a", 12));
        composition = rules.SetSourceRestrictions(composition, ["source:one"]);
        var view = rules.View(composition);
        var browse = view.Selections.Single(selection => selection.Id == $"{_rootId}/browse");

        browse.CandidateResults.Select(candidate => candidate.Element.Name).Should().Equal("Silverleaf", "Copper");
        view.Sources.Single(source => source.Id == "source:one").Selected.Should().BeTrue();
        view.Sources.Single(source => source.Id == "source:two").Selected.Should().BeFalse();
        view.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(7);
        var rejectedCandidate = () => rules.RecordChoice(composition, browse.Id, ["fixture:candidate:silverglass"]);
        rejectedCandidate.Should().Throw<ArgumentException>();
        var rejectedSource = () => rules.SetSourceRestrictions(composition, ["source:missing"]);
        rejectedSource.Should().Throw<ArgumentException>();

        composition = rules.SetSourceRestrictions(composition, []);
        rules.View(composition).Selections.Single(selection => selection.Id == browse.Id).CandidateResults
            .Should().BeEmpty();
        rules.View(composition).Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(7);
    }

    [TestMethod]
    public void RehydratedOverCapacitySelection_SuppressesEveryAnswerEffectAndDescendantUntilResolved()
    {
        var pack = JsonNode.Parse(_syntheticPack)!.AsObject();
        var elements = pack["elements"]!.AsArray();
        var silverleaf = elements.Single(element =>
            element?["id"]?.GetValue<string>() == "fixture:candidate:silverleaf")!.AsObject();
        silverleaf["rules"]!.AsArray().Add(JsonNode.Parse(
            """{"id":"descendant","kind":"grant","target":"fixture:feature:over-capacity-descendant"}"""));
        elements.Add(JsonNode.Parse(
            """{"id":"fixture:feature:over-capacity-descendant","name":"Over-capacity descendant","type":"feature","ruleset":"DND5E5","source":"source:one","rules":[{"id":"effect","kind":"statistic","target":{"subject":"character","statistic":"probe.descendant"},"operation":"increase","value":13}]}"""));

        var interpreter = new ContentPackInterpreter();
        var document = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(pack.ToJsonString());
        var rules = new BuildRules(interpreter.Interpret(document), _binding);
        ICharacterComposition composition = rules.ChangeAbilityGeneration(rules.Initialize(_binding), "physical-dice", false);
        composition = Assign(rules, composition, ("a", 12));
        composition = RehydrateWithChoices(composition, $"{_rootId}/browse",
            "fixture:candidate:silverleaf", "fixture:candidate:silverglass");
        rules.Validate(composition);

        var overCapacity = rules.View(composition);
        var browse = overCapacity.Selections.Single(selection => selection.Id == $"{_rootId}/browse");
        browse.Answers.Should().Equal("fixture:candidate:silverleaf", "fixture:candidate:silverglass");
        browse.ExcessCount.Should().Be(1);
        browse.AnswerStatuses.Should().OnlyContain(answer => answer.State == AnswerState.Invalid
            && answer.Reasons.Single().Code == "answer.excess");
        overCapacity.RetainedAnswers.Where(answer => answer.DecisionId == browse.Id)
            .Select(answer => answer.AnswerId).Should().Equal("fixture:candidate:silverleaf", "fixture:candidate:silverglass");
        overCapacity.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(7);
        overCapacity.Statistics.Should().NotContain(statistic => statistic.Id == "probe.descendant");
        overCapacity.Selections.Should().NotContain(selection => selection.Id.StartsWith(browse.Id + "/", StringComparison.Ordinal));
        overCapacity.BuildComplete.Should().BeFalse();
        overCapacity.CompletionIssues.Should().Contain(issue => issue.Code == "decision.excess");

        composition = rules.RecordChoice(composition, browse.Id, ["fixture:candidate:silverleaf"]);
        var resolved = rules.View(composition);
        resolved.Selections.Single(selection => selection.Id == browse.Id).AnswerStatuses
            .Should().ContainSingle(answer => answer.AnswerId == "fixture:candidate:silverleaf"
                && answer.State == AnswerState.Active);
        resolved.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(8);
        resolved.Statistics.Single(statistic => statistic.Id == "probe.descendant").Value.Should().Be(13);
    }

    [TestMethod]
    public void QualificationConvergesAcrossLongCascadeAndKeepsIndependentGrant()
    {
        const int chainLength = 7;
        var (rules, composition) = NewQualificationChain(chainLength);
        var initiallyValid = rules.View(composition);
        var initiallyActiveAnswers = initiallyValid.Selections
            .Where(selection => selection.Id.StartsWith($"{_rootId}/chain-", StringComparison.Ordinal))
            .SelectMany(selection => selection.AnswerStatuses).ToArray();
        initiallyActiveAnswers.Should().HaveCount(chainLength);
        initiallyActiveAnswers.Should().OnlyContain(answer => answer.State == AnswerState.Active);
        var initialChainStatistics = initiallyValid.Statistics
            .Where(statistic => statistic.Id.StartsWith("probe.chain.", StringComparison.Ordinal)).ToArray();
        initialChainStatistics.Should().HaveCount(chainLength);
        initialChainStatistics.Should().OnlyContain(statistic => statistic.Value == 1);

        composition = Assign(rules, composition, ("a", 8));
        var revalidated = rules.View(composition);
        var chainAnswers = revalidated.Selections
            .Where(selection => selection.Id.StartsWith($"{_rootId}/chain-", StringComparison.Ordinal))
            .SelectMany(selection => selection.AnswerStatuses).ToArray();
        chainAnswers.Should().HaveCount(chainLength);
        chainAnswers.Should().OnlyContain(answer => answer.State == AnswerState.Invalid);
        revalidated.Statistics.Should().NotContain(statistic => statistic.Id.StartsWith("probe.chain.", StringComparison.Ordinal));
        revalidated.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(7);
    }

    [TestMethod]
    public void MutuallySupportingSavedAnswers_AreReportedAsUnresolvedAndApplyNoEffects()
    {
        var pack = JsonNode.Parse(_syntheticPack)!.AsObject();
        var elements = pack["elements"]!.AsArray();
        var root = elements.Single(element => element?["id"]?.GetValue<string>() == _rootId)!.AsObject();
        root["rules"]!.AsArray().Add(JsonNode.Parse(
            """{"id":"cycle-a","kind":"selection","options":{"ids":["fixture:cycle:a"]}}"""));
        root["rules"]!.AsArray().Add(JsonNode.Parse(
            """{"id":"cycle-b","kind":"selection","options":{"ids":["fixture:cycle:b"]}}"""));
        elements.Add(JsonNode.Parse(
            """{"id":"fixture:cycle:a","name":"Cycle A","type":"candidate","ruleset":"DND5E5","source":"source:one","requirement":{"subject":"character","statistic":"probe.cycle-b","atLeast":1},"rules":[{"id":"effect","kind":"statistic","target":{"subject":"character","statistic":"probe.cycle-a"},"operation":"increase","value":1}]}"""));
        elements.Add(JsonNode.Parse(
            """{"id":"fixture:cycle:b","name":"Cycle B","type":"candidate","ruleset":"DND5E5","source":"source:one","requirement":{"subject":"character","statistic":"probe.cycle-a","atLeast":1},"rules":[{"id":"effect","kind":"statistic","target":{"subject":"character","statistic":"probe.cycle-b"},"operation":"increase","value":1}]}"""));

        var interpreter = new ContentPackInterpreter();
        var document = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(pack.ToJsonString());
        var rules = new BuildRules(interpreter.Interpret(document), _binding);
        ICharacterComposition composition = rules.ChangeAbilityGeneration(rules.Initialize(_binding), "physical-dice", false);
        composition = Assign(rules, composition, ("a", 12));
        composition = RehydrateWithChoices(composition, $"{_rootId}/cycle-a", "fixture:cycle:a");
        composition = RehydrateWithChoices(composition, $"{_rootId}/cycle-b", "fixture:cycle:b");

        var view = rules.View(composition);
        foreach (var decision in new[] { "cycle-a", "cycle-b" })
        {
            view.Selections.Single(selection => selection.Id == $"{_rootId}/{decision}")
                .AnswerStatuses.Should().ContainSingle(answer => answer.State == AnswerState.Invalid
                    && answer.Reasons.Single().Code == "requirement.cycle");
        }

        view.Statistics.Should().NotContain(statistic =>
            statistic.Id == "probe.cycle-a" || statistic.Id == "probe.cycle-b");
        view.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(7);
        view.BuildComplete.Should().BeFalse();
    }

    [TestMethod]
    public void MissingOrNullSourceState_IsInvalidForNewBindingButEmptyRemainsExplicit()
    {
        var (rules, composition) = NewBuild(includeCycle: false);
        foreach (var missing in new[] { true, false })
        {
            var json = JsonNode.Parse(JsonSerializer.Serialize(composition, composition.GetType()))!.AsObject();
            var facts = json["Facts"]!.AsObject();
            if (missing)
            {
                facts.Remove("SourceIds");
            }
            else
            {
                facts["SourceIds"] = null;
            }

            var restored = DeserializeSavedComposition(json.ToJsonString());
            var validate = () => rules.Validate(restored);
            validate.Should().Throw<InvalidSavedBuildCompositionException>()
                .WithMessage("*missing explicit Source restrictions*");
            var view = () => rules.View(restored);
            view.Should().Throw<InvalidSavedBuildCompositionException>()
                .WithMessage("*missing explicit Source restrictions*");
        }

        composition = rules.SetSourceRestrictions(composition, []);
        composition = DeserializeSavedComposition(JsonSerializer.Serialize(composition, composition.GetType()));
        rules.Validate(composition);
        var empty = rules.View(composition);
        empty.Sources.Should().OnlyContain(source => !source.Selected);
        empty.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(7);
    }

    [TestMethod]
    public void InvalidSavedFactsUseSpecificFailure_WhileUnexpectedEvaluationLimitsRemainGeneric()
    {
        var (rules, composition) = NewBuild(includeCycle: false);
        var json = JsonNode.Parse(JsonSerializer.Serialize(composition, composition.GetType()))!.AsObject();
        json["Facts"]!.AsObject().Remove("SourceIds");
        var invalidSavedComposition = DeserializeSavedComposition(json.ToJsonString());

        var validate = () => rules.Validate(invalidSavedComposition);
        validate.Should().Throw<InvalidSavedBuildCompositionException>()
            .WithMessage("*missing explicit Source restrictions*");
        typeof(InvalidOperationException).IsAssignableFrom(typeof(InvalidSavedBuildCompositionException))
            .Should().BeFalse();
        typeof(InvalidCharacterStateException).IsAssignableFrom(typeof(InvalidSavedBuildCompositionException))
            .Should().BeTrue();

        var pack = JsonNode.Parse(_syntheticPack)!.AsObject();
        var elements = pack["elements"]!.AsArray();
        var root = elements.Single(element => element?["id"]?.GetValue<string>() == _rootId)!.AsObject();
        root["rules"]!.AsArray().Add(JsonNode.Parse(
            """{"id":"depth-root","kind":"grant","target":"fixture:depth:0"}"""));
        const int chainLength = 32;
        for (var index = 0; index < chainLength; index++)
        {
            var rulesForElement = index + 1 == chainLength
                ? "[]"
                : $$"""[{"id":"next","kind":"grant","target":"fixture:depth:{{index + 1}}"}]""";
            elements.Add(JsonNode.Parse(
                $$"""{"id":"fixture:depth:{{index}}","name":"Depth {{index}}","type":"feature","ruleset":"DND5E5","source":"source:one","rules":{{rulesForElement}}}"""));
        }

        var interpreter = new ContentPackInterpreter();
        var document = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(pack.ToJsonString());
        var deepRules = new BuildRules(interpreter.Interpret(document), _binding);
        var evaluate = () => deepRules.View(composition);

        evaluate.Should().Throw<InvalidOperationException>()
            .WithMessage("*content graph exceeds supported limits*");
    }

    [TestMethod]
    public void StructuralRulesetValidation_UsesTypedFailureOnlyForMalformedComposition()
    {
        var ruleset = new Ruleset();
        ICharacterComposition wrongType = new UnsupportedComposition();
        var validateWrongType = () => ruleset.Validate(wrongType);
        validateWrongType.Should().Throw<InvalidSavedBuildCompositionException>();

        var deserializeUnsupportedStage = () => DeserializeSavedComposition(
            """{"Build":{"Stage":"unsupported-stage"},"Facts":null}""");
        deserializeUnsupportedStage.Should().Throw<InvalidSavedBuildCompositionException>();

        var initializationOnly = ruleset.Initialize(_binding);
        ruleset.Validate(initializationOnly);
    }

    [TestMethod]
    public void ExplicitNullOptionOverrides_AreRejectedOnlyAfterPinnedRulesValidation()
    {
        var (rules, composition) = NewBuild(includeCycle: false);
        var serialized = JsonNode.Parse(JsonSerializer.Serialize(composition, composition.GetType()))!.AsObject();

        var missing = JsonNode.Parse(serialized.ToJsonString())!.AsObject();
        missing["Facts"]!.AsObject().Remove("OptionOverrides");
        var restoredMissing = DeserializeSavedComposition(missing.ToJsonString());
        restoredMissing.Facts!.OptionOverrides.Should().BeEmpty();
        rules.Validate(restoredMissing);

        var explicitEmpty = JsonNode.Parse(serialized.ToJsonString())!.AsObject();
        explicitEmpty["Facts"]!["OptionOverrides"] = new JsonObject();
        var restoredEmpty = DeserializeSavedComposition(explicitEmpty.ToJsonString());
        restoredEmpty.Facts!.OptionOverrides.Should().BeEmpty();
        rules.Validate(restoredEmpty);

        var explicitNull = JsonNode.Parse(serialized.ToJsonString())!.AsObject();
        explicitNull["Facts"]!["OptionOverrides"] = null;
        var restoredNull = DeserializeSavedComposition(explicitNull.ToJsonString());
        restoredNull.Facts!.OptionOverrides.Should().BeNull();

        // Structural reconstitution must leave pin-dependent Facts untouched.
        var structurallyReconstituted = new CharacterBuild(new Ruleset(), _binding, restoredNull);
        structurallyReconstituted.Composition.Should().BeSameAs(restoredNull);

        var validateAfterPinResolution = () => rules.Validate(restoredNull);
        validateAfterPinResolution.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void MalformedNestedSavedFacts_AreClassifiedBeforeValidationOrEvaluation()
    {
        var (rules, composition) = NewBuild(includeCycle: false);
        const string decisionId = $"{_rootId}/browse";
        var malformedCases = new (string Name, Action<JsonObject> Corrupt)[]
        {
            ("null Source ID", facts => facts["SourceIds"] = new JsonArray((JsonNode?)null)),
            ("empty Source ID", facts => facts["SourceIds"] = new JsonArray(JsonValue.Create(""))),
            ("null Choices map", facts => facts["Choices"] = null),
            ("null Choice answers", facts => facts["Choices"]!.AsObject()[decisionId] = null),
            ("null Choice answer ID", facts =>
                facts["Choices"]!.AsObject()[decisionId] = new JsonArray((JsonNode?)null)),
            ("empty Choice decision ID", facts => facts["Choices"]!.AsObject()[""] = new JsonArray()),
            ("empty Choice answer ID", facts =>
                facts["Choices"]!.AsObject()[decisionId] = new JsonArray(JsonValue.Create(""))),
            ("null Inputs map", facts => facts["Inputs"] = null),
            ("null Receipts list", facts => facts["Receipts"] = null),
            ("null Receipt", facts => facts["Receipts"] = new JsonArray((JsonNode?)null)),
            ("null receipt Selection ID", facts => facts["Receipts"] = JsonNode.Parse(
                """[{"SelectionId":null,"OptionId":"option:old","Gold":0,"Items":[]}]""")),
            ("empty receipt Option ID", facts => facts["Receipts"] = JsonNode.Parse(
                """[{"SelectionId":"selection:old","OptionId":"","Gold":0,"Items":[]}]""")),
            ("null receipt Items", facts => facts["Receipts"] = JsonNode.Parse(
                """[{"SelectionId":"selection:old","OptionId":"option:old","Gold":0,"Items":null}]""")),
            ("null receipt item", facts => facts["Receipts"] = JsonNode.Parse(
                """[{"SelectionId":"selection:old","OptionId":"option:old","Gold":0,"Items":[null]}]""")),
            ("null owned-item ID", facts => facts["Receipts"] = JsonNode.Parse(
                """[{"SelectionId":"selection:old","OptionId":"option:old","Gold":0,"Items":[{"Id":null,"ElementId":"fixture:item","Quantity":1}]}]""")),
            ("empty owned-item Element ID", facts => facts["Receipts"] = JsonNode.Parse(
                """[{"SelectionId":"selection:old","OptionId":"option:old","Gold":0,"Items":[{"Id":"item:old","ElementId":"","Quantity":1}]}]""")),
            ("nonpositive owned-item quantity", facts => facts["Receipts"] = JsonNode.Parse(
                """[{"SelectionId":"selection:old","OptionId":"option:old","Gold":0,"Items":[{"Id":"item:old","ElementId":"fixture:item","Quantity":0}]}]"""))
        };

        foreach (var (name, corrupt) in malformedCases)
        {
            var json = JsonNode.Parse(JsonSerializer.Serialize(composition, composition.GetType()))!.AsObject();
            corrupt(json["Facts"]!.AsObject());
            var restored = DeserializeSavedComposition(json.ToJsonString());
            var validate = () => rules.Validate(restored);
            validate.Should().Throw<InvalidSavedBuildCompositionException>(name);
            var evaluate = () => rules.View(restored);
            evaluate.Should().Throw<InvalidSavedBuildCompositionException>(name);
        }
    }

    [TestMethod]
    public void MalformedJsonMemberShapes_AreRejectedAsJsonErrorsForThePersistenceBoundary()
    {
        var (_, composition) = NewBuild(includeCycle: false);
        const string decisionId = $"{_rootId}/browse";
        var malformedCases = new (string Name, Action<JsonObject> Corrupt)[]
        {
            ("missing Choices map", facts => facts.Remove("Choices")),
            ("Choices map is not an object", facts => facts["Choices"] = JsonValue.Create("not-an-object")),
            ("Choice answer is not an array", facts =>
                facts["Choices"]!.AsObject()[decisionId] = JsonValue.Create("not-an-array")),
            ("missing Inputs map", facts => facts.Remove("Inputs")),
            ("missing Receipts list", facts => facts.Remove("Receipts")),
            ("Receipts is not an array", facts => facts["Receipts"] = JsonValue.Create("not-an-array")),
            ("Receipt Items is not an array", facts => facts["Receipts"] = JsonNode.Parse(
                """[{"SelectionId":"selection:old","OptionId":"option:old","Gold":0,"Items":"not-an-array"}]"""))
        };

        foreach (var (name, corrupt) in malformedCases)
        {
            var json = JsonNode.Parse(JsonSerializer.Serialize(composition, composition.GetType()))!.AsObject();
            corrupt(json["Facts"]!.AsObject());
            var deserialize = () => DeserializeSavedComposition(json.ToJsonString());
            deserialize.Should().Throw<JsonException>(name);
        }
    }

    [TestMethod]
    public void MissingOrNullSourceState_UsesOnlyTheExactLegacyReferenceDefault()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json")!;
        using var reader = new StreamReader(stream);
        var interpreter = new ContentPackInterpreter();
        var document = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(reader.ReadToEnd());
        var pack = interpreter.Interpret(document);
        var binding = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var rules = new BuildRules(pack, binding);

        foreach (var sourceState in new[] { "missing", "null" })
        {
            var sourceProperty = sourceState == "missing" ? "" : ",\"SourceIds\":null";
            var payload = "{\"Build\":{\"Stage\":\"awaiting-choices\"},\"Facts\":{\"Choices\":{},\"Inputs\":{},"
                + "\"Receipts\":[],\"ArmorId\":null,\"WeaponId\":null" + sourceProperty + "}}";
            var composition = DeserializeSavedComposition(payload);
            rules.Validate(composition);
            rules.View(composition).Sources.Should().ContainSingle(source => source.Id == "source:srd-5.2.1"
                && source.Selected);
        }
    }

    [TestMethod]
    public void NonReferenceSourceLessPack_IsReadableButCannotConstructAnF04Build()
    {
        var sourceLess = JsonNode.Parse(_syntheticPack)!.AsObject();
        sourceLess.Remove("sources");
        foreach (var element in sourceLess["elements"]!.AsArray())
        {
            element!.AsObject().Remove("source");
        }

        var (_, content) = Interpret(sourceLess.ToJsonString());
        content.PackId.Should().Be("fixture-f04");
        content.Sources.Should().BeEmpty();
        content.Elements.Values.Should().OnlyContain(element => element.SourceId == null);

        var build = () => new BuildRules(content, _binding);
        build.Should().Throw<InvalidOperationException>()
            .WithMessage("*does not support Source-aware Character building*");
    }

    [TestMethod]
    public void OriginReplacement_RetainsDormantAnswersAtTheirOriginalDecisionAndRestoresThem()
    {
        var (rules, composition) = NewBuild(includeCycle: false);
        composition = AssignAll(rules, composition);
        var originDecision = $"{_rootId}/origin";
        composition = rules.RecordChoice(composition, originDecision, ["fixture:origin:alpha"]);
        var alphaDecision = $"{originDecision}/fixture:origin:alpha/detail";
        composition = rules.RecordChoice(composition, alphaDecision, ["fixture:answer:alpha"]);
        rules.View(composition).Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(23);

        composition = rules.RecordChoice(composition, originDecision, ["fixture:origin:beta"]);
        var dormant = rules.View(composition);
        dormant.RetainedAnswers.Should().ContainSingle(answer => answer.DecisionId == alphaDecision
            && answer.AnswerId == "fixture:answer:alpha" && answer.State == AnswerState.Dormant);
        dormant.Selections.Should().NotContain(selection => selection.Id == alphaDecision);
        dormant.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(7);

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
    public void InvalidRecordedAnswer_IsRetainedInactiveAndDoesNotSelectAReplacement()
    {
        var (rules, composition) = NewBuild(includeCycle: false);
        composition = Assign(rules, composition, ("a", 12));
        var browseId = $"{_rootId}/browse";
        composition = rules.RecordChoice(composition, browseId, ["fixture:candidate:silverleaf"]);
        rules.View(composition).Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(8);

        composition = Assign(rules, composition, ("a", 8));
        var invalid = rules.View(composition);
        var browse = invalid.Selections.Single(selection => selection.Id == browseId);
        browse.Answers.Should().Equal("fixture:candidate:silverleaf");
        browse.AnswerStatuses.Should().ContainSingle(answer => answer.State == AnswerState.Invalid
            && answer.AnswerId == "fixture:candidate:silverleaf"
            && answer.Reasons.Single().Code == "requirement.unmet");
        browse.Options.Should().NotContain(option => option.Id == "fixture:candidate:silverglass");
        invalid.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(7);
        invalid.BuildComplete.Should().BeFalse();
        invalid.CompletionIssues.Should().Contain(issue => issue.Code == "decision.invalid");

        composition = Assign(rules, composition, ("a", 12));
        rules.View(composition).Selections.Single(selection => selection.Id == browseId)
            .AnswerStatuses.Should().ContainSingle(answer => answer.State == AnswerState.Active);
    }

    [TestMethod]
    public void CharacterOptionDefaultsOverridesAndClearUseOfferThenElementThenImplicitPrecedence()
    {
        var (rules, composition) = NewBuild(includeCycle: false);
        var defaults = rules.View(composition).CharacterOptionGroups.Single();
        var extra = defaults.Offers.Single(offer => offer.Id == "extra");
        extra.EffectiveEnabled.Should().BeTrue();
        extra.DefaultSource.Should().Be("offer");
        extra.Override.Should().BeNull();
        extra.OriginId.Should().Be($"{_rootId}/option/extra");
        var defaultOn = defaults.Offers.Single(offer => offer.Id == "default-on");
        defaultOn.EffectiveEnabled.Should().BeTrue();
        defaultOn.DefaultSource.Should().Be("element");
        var defaultOff = defaults.Offers.Single(offer => offer.Id == "default-off");
        defaultOff.EffectiveEnabled.Should().BeFalse();
        defaultOff.DefaultSource.Should().Be("implicit");

        composition = rules.SetCharacterOptionOverride(composition, "extra", false);
        var disabled = rules.View(composition);
        var disabledOffer = disabled.CharacterOptionGroups.Single().Offers.Single(offer => offer.Id == "extra");
        disabledOffer.EffectiveEnabled.Should().BeFalse();
        disabledOffer.Override.Should().BeFalse();
        disabledOffer.DefaultSource.Should().Be("override");
        disabled.Selections.Should().NotContain(selection => selection.Id == $"{_rootId}/option/extra/detail");

        composition = rules.SetCharacterOptionOverride(composition, "extra", null);
        var clearedOffer = rules.View(composition).CharacterOptionGroups.Single().Offers.Single(offer => offer.Id == "extra");
        clearedOffer.EffectiveEnabled.Should().BeTrue();
        clearedOffer.Override.Should().BeNull();
        clearedOffer.DefaultSource.Should().Be("offer");
        var rejectedOverride = () => rules.SetCharacterOptionOverride(composition, "not-offered", true);
        rejectedOverride.Should().Throw<ArgumentException>();
    }

    [TestMethod]
    public void DisablingOptionRetainsItsAnswerDormantWhileAnIndependentGrantRemainsAvailable()
    {
        var (rules, composition) = NewBuild(includeCycle: false);
        composition = AssignAll(rules, composition);
        composition = rules.RecordChoice(composition, $"{_rootId}/independent", ["fixture:switch:grant"]);
        var optionDecision = $"{_rootId}/option/extra/detail";
        composition = rules.RecordChoice(composition, optionDecision, ["fixture:answer:extra"]);
        var independentDecision = $"{_rootId}/independent/fixture:switch:grant/extra/detail";
        var enabled = rules.View(composition);
        enabled.Selections.Should().Contain(selection => selection.Id == independentDecision);

        composition = rules.SetCharacterOptionOverride(composition, "extra", false);
        var disabled = rules.View(composition);
        disabled.Selections.Should().Contain(selection => selection.Id == independentDecision);
        disabled.Selections.Should().NotContain(selection => selection.Id == optionDecision);
        disabled.RetainedAnswers.Should().ContainSingle(answer => answer.DecisionId == optionDecision
            && answer.AnswerId == "fixture:answer:extra" && answer.State == AnswerState.Dormant);
        disabled.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(7);

        composition = rules.SetCharacterOptionOverride(composition, "extra", true);
        var restored = rules.View(composition);
        restored.Selections.Should().Contain(selection => selection.Id == optionDecision);
        restored.RetainedAnswers.Should().ContainSingle(answer => answer.DecisionId == optionDecision
            && answer.AnswerId == "fixture:answer:extra" && answer.State == AnswerState.Active);
        restored.Statistics.Single(statistic => statistic.Id == "probe.points").Value.Should().Be(71);
    }

    [TestMethod]
    public void DndStagesAreRulesetOwnedAndCompletedBuildCanRemainSheetUnready()
    {
        var (rules, composition) = NewBuild(includeCycle: true);
        composition = AssignAll(rules, composition);
        composition = CompleteSyntheticDecisions(rules, composition);
        var view = rules.View(composition);

        view.Stages.Select(stage => stage.Id)
            .Should().Equal("concept", "origin", "class", "abilities", "equipment", "review");
        view.Stages.SelectMany(stage => stage.Sections).Select(section => section.Id)
            .Should().Equal("concept.details", "origin.decisions", "class.decisions", "class.options",
                "abilities.inputs", "equipment.decisions", "equipment.inventory", "review.summary");
        view.Stages.Single(stage => stage.Id == "origin").Sections.Single().DecisionIds
            .Should().Contain($"{_rootId}/browse").And.Contain($"{_rootId}/origin");
        view.Stages.Single(stage => stage.Id == "abilities").Sections.Single().AbilityIds
            .Should().Equal("a", "b", "c", "d", "e", "dexterity");
        view.BuildComplete.Should().BeTrue();
        view.SheetReady.Should().BeFalse();
        view.Statistics.Single(statistic => statistic.Id == "probe.cycle").Value.Should().BeNull();
        view.ReadinessIssues.Should().Contain(issue => issue.Code == "calculation.cycle"
            && issue.Dependencies.Any(subject => subject.Id == "probe.cycle"));
        view.Stages.Single(stage => stage.Id == "review").State.Should().Be("unavailable");
    }

    [TestMethod]
    public void UnresolvedRequiredSheetCalculation_KeepsCompleteBuildAndReportsExactOutput()
    {
        var (rules, composition) = NewBuild(includeCycle: false,
            includeRequiredUnresolvedSheetCalculation: true);
        composition = AssignAll(rules, composition);
        composition = CompleteSyntheticDecisions(rules, composition);

        var view = rules.View(composition);

        view.BuildComplete.Should().BeTrue();
        view.CompletionIssues.Should().BeEmpty();
        view.Selections.SelectMany(selection => selection.AnswerStatuses)
            .Should().OnlyContain(answer => answer.State == AnswerState.Active);
        view.SheetReady.Should().BeFalse();
        var requiredCalculation = view.Statistics.Single(statistic => statistic.Id == "probe.sheet-result");
        requiredCalculation.Value.Should().BeNull();
        requiredCalculation.Sources.Should().ContainSingle().Which.Should().Be($"{_rootId}/required-sheet-result");
        view.Statistics.Should().NotContain(statistic => statistic.Id == "probe.missing");
        var issue = requiredCalculation.CalculationIssues.Should().ContainSingle().Which;
        issue.Code.Should().Be("calculation.unresolved");
        issue.Message.Should().Be("The statistic could not be calculated from the current independent inputs.");
        issue.Subject.Should().Be(new DiagnosticSubject("statistic", "probe.sheet-result", null));
        issue.Dependencies.Should().ContainSingle()
            .Which.Should().Be(new DiagnosticSubject("statistic", "probe.missing", null));
        view.ReadinessIssues.Should().ContainSingle().Which.Should().Be(issue);
        var unresolvedEntry = view.Entries.Single(entry => entry.Id == $"{_rootId}/sheet/required-result");
        unresolvedEntry.Usage.Should().Be("Unavailable");
        unresolvedEntry.Sources.Should().Equal(_rootId);
        unresolvedEntry.CalculationIssues.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new EligibilityReason("calculation.unresolved",
                "The reminder depends on an unresolved current calculation.",
                new("entry", $"{_rootId}/sheet/required-result", _rootId), []));
        view.Stages.Single(stage => stage.Id == "review").State.Should().Be("unavailable");
    }

    [TestMethod]
    public void ReferenceBuildRetainsExactSixStageProjectionAndCurrentSourceDefault()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json")!;
        using var reader = new StreamReader(stream);
        var interpreter = new ContentPackInterpreter();
        var document = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(reader.ReadToEnd());
        var pack = interpreter.Interpret(document);
        var binding = new CharacterContentBinding("srd-5.2.1", "0.2.0", "srd521:character:default");
        var rules = new BuildRules(pack, binding);
        var view = rules.View(rules.Initialize(binding));

        view.Stages.Select(stage => stage.Id)
            .Should().Equal("concept", "origin", "class", "abilities", "equipment", "review");
        view.Sources.Should().ContainSingle(source => source.Id == "source:srd-5.2.1" && source.Selected);
        view.Stages.SelectMany(stage => stage.Sections).Select(section => section.Id)
            .Should().Equal("concept.details", "origin.decisions", "class.decisions", "class.options",
                "abilities.inputs", "equipment.decisions", "equipment.inventory", "review.summary");
    }

    private static (BuildRules Rules, ICharacterComposition Composition) NewBuild(bool includeCycle,
        bool includeSelfQualifying = false, bool additionalPreview = false, int browseCount = 1,
        bool includeRequiredUnresolvedSheetCalculation = false)
    {
        var json = _syntheticPack;
        if (includeRequiredUnresolvedSheetCalculation)
        {
            var pack = JsonNode.Parse(json)!.AsObject();
            var elements = pack["elements"]!.AsArray();
            var root = elements.Single(element => element?["id"]?.GetValue<string>() == _rootId)!.AsObject();
            root["rules"]!.AsArray().Add(JsonNode.Parse(
                """{"id":"required-sheet-result","kind":"statistic","target":{"subject":"character","statistic":"probe.sheet-result"},"operation":"increase","value":"probe.missing + 1"}"""));
            root["sheet"] = JsonNode.Parse(
                """{"values":{"required-result":"probe.sheet-result"},"entries":[{"id":"required-result","usage":"{{required-result}}"}]}""");
            var optional = elements.Single(element =>
                element?["id"]?.GetValue<string>() == "fixture:candidate:silverglass")!.AsObject();
            optional["rules"]!.AsArray().Add(JsonNode.Parse(
                """{"id":"optional-missing-target","kind":"statistic","target":{"subject":"character","statistic":"probe.missing"},"operation":"increase","value":1}"""));
            json = pack.ToJsonString();
        }

        if (includeSelfQualifying)
        {
            json = json.Replace(
                "\"fixture:candidate:unresolved\"]}",
                "\"fixture:candidate:unresolved\",\"fixture:candidate:self\"]}",
                StringComparison.Ordinal)
                .Replace(
                    "\"id\":\"fixture:candidate:unmet\",\"name\":\"Copper\"",
                    "\"id\":\"fixture:candidate:self\",\"name\":\"Self-qualifying\",\"type\":\"candidate\",\"ruleset\":\"DND5E5\",\"source\":\"source:one\",\"description\":\"A candidate whose own grant must not satisfy its requirement.\",\"requirement\":{\"subject\":\"character\",\"statistic\":\"probe.points\",\"atLeast\":8},\"rules\":[{\"id\":\"points\",\"kind\":\"statistic\",\"target\":{\"subject\":\"character\",\"statistic\":\"probe.points\"},\"operation\":\"increase\",\"value\":1}]},{\"id\":\"fixture:candidate:unmet\",\"name\":\"Copper\"",
                    StringComparison.Ordinal);
        }

        if (additionalPreview)
        {
            json = json.Replace(
                "\"name\":\"Silverglass\",\"type\":\"candidate\",\"ruleset\":\"DND5E5\",\"source\":\"source:two\",\"description\":\"Silver glass for the fixture.\",\"requirement\":{\"subject\":\"character\",\"abilityInput\":\"a\",\"atLeast\":10}",
                "\"name\":\"Silverglass\",\"type\":\"candidate\",\"ruleset\":\"DND5E5\",\"source\":\"source:two\",\"description\":\"Silver glass for the fixture.\",\"requirement\":{\"subject\":\"character\",\"statistic\":\"probe.points\",\"atLeast\":8}",
                StringComparison.Ordinal);
        }

        if (browseCount != 1)
        {
            json = json.Replace(
                "\"id\":\"browse\",\"kind\":\"selection\",\"options\"",
                $"\"id\":\"browse\",\"kind\":\"selection\",\"count\":{browseCount},\"options\"",
                StringComparison.Ordinal);
        }

        if (includeCycle)
        {
            json = json.Replace(
                """{"id":"base","kind":"statistic","target":{"subject":"character","statistic":"probe.points"},"operation":"increase","value":0}""",
                """{"id":"base","kind":"statistic","target":{"subject":"character","statistic":"probe.points"},"operation":"increase","value":0},{"id":"cycle","kind":"statistic","target":{"subject":"character","statistic":"probe.cycle"},"operation":"increase","value":"probe.cycle"}""",
                StringComparison.Ordinal)
                .Replace(
                    """{"subject":"character","abilityInput":"b","atLeast":10}""",
                    """{"subject":"character","statistic":"probe.cycle","atLeast":1}""",
                    StringComparison.Ordinal);
        }

        var interpreter = new ContentPackInterpreter();
        var document = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(json);
        var rules = new BuildRules(interpreter.Interpret(document), _binding);
        var composition = rules.ChangeAbilityGeneration(rules.Initialize(_binding), "physical-dice", false);
        return (rules, composition);
    }

    private static (BuildRules Rules, ICharacterComposition Composition) NewQualificationChain(int length)
    {
        var pack = JsonNode.Parse(_syntheticPack)!.AsObject();
        var elements = pack["elements"]!.AsArray();
        var root = elements.Single(element => element?["id"]?.GetValue<string>() == _rootId)!.AsObject();
        var rootRules = root["rules"]!.AsArray();
        for (var index = 0; index < length; index++)
        {
            JsonNode requirement = index == 0
                ? new JsonObject
                {
                    ["subject"] = "character",
                    ["abilityInput"] = "a",
                    ["atLeast"] = 10
                }
                : new JsonObject
                {
                    ["subject"] = "character",
                    ["statistic"] = $"probe.chain.{index - 1}",
                    ["atLeast"] = 1
                };
            rootRules.Add(new JsonObject
            {
                ["id"] = $"chain-{index}",
                ["kind"] = "selection",
                ["options"] = new JsonObject
                {
                    ["ids"] = new JsonArray(JsonValue.Create($"fixture:chain:answer:{index}"))
                }
            });
            elements.Add(new JsonObject
            {
                ["id"] = $"fixture:chain:answer:{index}",
                ["name"] = $"Chain answer {index}",
                ["type"] = "candidate",
                ["ruleset"] = "DND5E5",
                ["source"] = "source:one",
                ["requirement"] = requirement,
                ["rules"] = new JsonArray(new JsonObject
                {
                    ["id"] = "effect",
                    ["kind"] = "statistic",
                    ["target"] = new JsonObject
                    {
                        ["subject"] = "character",
                        ["statistic"] = $"probe.chain.{index}"
                    },
                    ["operation"] = "increase",
                    ["value"] = 1
                })
            });
        }

        var interpreter = new ContentPackInterpreter();
        var document = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(pack.ToJsonString());
        var rules = new BuildRules(interpreter.Interpret(document), _binding);
        ICharacterComposition composition = rules.ChangeAbilityGeneration(rules.Initialize(_binding), "physical-dice", false);
        composition = Assign(rules, composition, ("a", 12));
        for (var index = 0; index < length; index++)
        {
            composition = rules.RecordChoice(composition, $"{_rootId}/chain-{index}", [$"fixture:chain:answer:{index}"]);
        }

        return (rules, composition);
    }

    private static CharacterComposition RehydrateWithChoices(ICharacterComposition composition,
        string decisionId, params string[] answers)
    {
        var json = JsonNode.Parse(JsonSerializer.Serialize(composition, composition.GetType()))!.AsObject();
        var choices = json["Facts"]!["Choices"]!.AsObject();
        choices[decisionId] = new JsonArray(answers.Select(answer => (JsonNode?)JsonValue.Create(answer)).ToArray());
        return DeserializeSavedComposition(json.ToJsonString());
    }

    private static CharacterComposition DeserializeSavedComposition(string json)
    {
        return (CharacterComposition)new Ruleset().DeserializePersistedComposition(json);
    }

    private static (ContentPackDocument Document, ContentPack Content) Interpret(string json)
    {
        var interpreter = new ContentPackInterpreter();
        var document = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(json);
        return (document, interpreter.Interpret(document));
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

    private static ICharacterComposition CompleteSyntheticDecisions(BuildRules rules, ICharacterComposition composition)
    {
        composition = rules.RecordChoice(composition, $"{_rootId}/browse", ["fixture:candidate:silverleaf"]);
        composition = rules.RecordChoice(composition, $"{_rootId}/origin", ["fixture:origin:alpha"]);
        composition = rules.RecordChoice(composition, $"{_rootId}/origin/fixture:origin:alpha/detail", ["fixture:answer:alpha"]);
        composition = rules.RecordChoice(composition, $"{_rootId}/independent", ["fixture:switch:none"]);
        composition = rules.RecordChoice(composition, $"{_rootId}/option/extra/detail", ["fixture:answer:extra"]);
        return composition;
    }

    private const string _syntheticPack = """
        {
          "format":"starlights-content/1",
          "id":"fixture-f04",
          "name":"F04 synthetic in-memory test declarations",
          "version":"1.0.0",
          "licence":"test-only",
          "attribution":"Original synthetic non-gameplay test declarations.",
          "sources":[
            {"id":"source:one","name":"Fixture Source One"},
            {"id":"source:two","name":"Fixture Source Two"}
          ],
          "elements":[
            {
              "id":"fixture:character:root","name":"Fixture Character","type":"character","ruleset":"DND5E5","source":"source:one",
              "properties":[{"kind":"standard-array","values":[15,14,13,12,10,8]}],
              "characterOptions":[{"id":"general","name":"General","offers":[
                {"id":"extra","target":"fixture:rule:extra","defaultEnabled":true},
                {"id":"default-on","target":"fixture:rule:default-on"},
                {"id":"default-off","target":"fixture:rule:default-off"}
              ]}],
              "rules":[
                {"id":"a","kind":"grant","target":"fixture:ability:a"},
                {"id":"b","kind":"grant","target":"fixture:ability:b"},
                {"id":"c","kind":"grant","target":"fixture:ability:c"},
                {"id":"d","kind":"grant","target":"fixture:ability:d"},
                {"id":"e","kind":"grant","target":"fixture:ability:e"},
                {"id":"dexterity","kind":"grant","target":"fixture:ability:dexterity"},
                {"id":"required","kind":"grant","target":"fixture:feature:required"},
                {"id":"base","kind":"statistic","target":{"subject":"character","statistic":"probe.points"},"operation":"increase","value":0},
                {"id":"browse","kind":"selection","options":{"ids":["fixture:candidate:silverleaf","fixture:candidate:silverglass","fixture:candidate:unmet","fixture:candidate:unresolved"]},"requirement":{"subject":"character","statistic":"probe.points","atLeast":1}},
                {"id":"origin","kind":"selection","options":{"ids":["fixture:origin:alpha","fixture:origin:beta"]}},
                {"id":"independent","kind":"selection","options":{"ids":["fixture:switch:grant","fixture:switch:none"]}}
              ]
            },
            {"id":"fixture:ability:a","name":"Ability A","type":"ability","ruleset":"DND5E5","source":"source:one","ability":{"prefix":"a","modifier":"floor((a.score - 10) / 2)"},"rules":[]},
            {"id":"fixture:ability:b","name":"Ability B","type":"ability","ruleset":"DND5E5","source":"source:one","ability":{"prefix":"b","modifier":"floor((b.score - 10) / 2)"},"rules":[]},
            {"id":"fixture:ability:c","name":"Ability C","type":"ability","ruleset":"DND5E5","source":"source:one","ability":{"prefix":"c","modifier":"floor((c.score - 10) / 2)"},"rules":[]},
            {"id":"fixture:ability:d","name":"Ability D","type":"ability","ruleset":"DND5E5","source":"source:one","ability":{"prefix":"d","modifier":"floor((d.score - 10) / 2)"},"rules":[]},
            {"id":"fixture:ability:e","name":"Ability E","type":"ability","ruleset":"DND5E5","source":"source:one","ability":{"prefix":"e","modifier":"floor((e.score - 10) / 2)"},"rules":[]},
            {"id":"fixture:ability:dexterity","name":"Ability Dexterity","type":"ability","ruleset":"DND5E5","source":"source:one","ability":{"prefix":"dexterity","modifier":"floor((dexterity.score - 10) / 2)"},"rules":[]},
            {"id":"fixture:feature:required","name":"Required Grant","type":"feature","ruleset":"DND5E5","source":"source:two","rules":[{"id":"points","kind":"statistic","target":{"subject":"character","statistic":"probe.points"},"operation":"increase","value":7}]},
            {"id":"fixture:candidate:silverleaf","name":"Silverleaf","type":"candidate","ruleset":"DND5E5","source":"source:one","description":"A silver leaf for the fixture.","requirement":{"subject":"character","abilityInput":"a","atLeast":10},"rules":[{"id":"points","kind":"statistic","target":{"subject":"character","statistic":"probe.points"},"operation":"increase","value":1}]},
            {"id":"fixture:candidate:silverglass","name":"Silverglass","type":"candidate","ruleset":"DND5E5","source":"source:two","description":"Silver glass for the fixture.","requirement":{"subject":"character","abilityInput":"a","atLeast":10},"rules":[{"id":"points","kind":"statistic","target":{"subject":"character","statistic":"probe.points"},"operation":"increase","value":2}]},
            {"id":"fixture:candidate:unmet","name":"Copper","type":"candidate","ruleset":"DND5E5","source":"source:one","description":"A candidate requiring a higher input.","requirement":{"subject":"character","abilityInput":"a","atLeast":15},"rules":[{"id":"points","kind":"statistic","target":{"subject":"character","statistic":"probe.points"},"operation":"increase","value":4}]},
            {"id":"fixture:candidate:unresolved","name":"Azure","type":"candidate","ruleset":"DND5E5","source":"source:two","description":"A candidate requiring another input.","requirement":{"subject":"character","abilityInput":"b","atLeast":10},"rules":[{"id":"points","kind":"statistic","target":{"subject":"character","statistic":"probe.points"},"operation":"increase","value":8}]},
            {"id":"fixture:origin:alpha","name":"Origin Alpha","type":"origin","ruleset":"DND5E5","source":"source:one","rules":[{"id":"detail","kind":"selection","options":{"ids":["fixture:answer:alpha"]}}]},
            {"id":"fixture:origin:beta","name":"Origin Beta","type":"origin","ruleset":"DND5E5","source":"source:one","rules":[{"id":"detail","kind":"selection","options":{"ids":["fixture:answer:beta"]}}]},
            {"id":"fixture:answer:alpha","name":"fixture:answer:alpha","type":"answer","ruleset":"DND5E5","source":"source:one","rules":[{"id":"points","kind":"statistic","target":{"subject":"character","statistic":"probe.points"},"operation":"increase","value":16}]},
            {"id":"fixture:answer:beta","name":"fixture:answer:beta","type":"answer","ruleset":"DND5E5","source":"source:one","rules":[{"id":"points","kind":"statistic","target":{"subject":"character","statistic":"probe.points"},"operation":"increase","value":32}]},
            {"id":"fixture:switch:grant","name":"Grant Switch","type":"switch","ruleset":"DND5E5","source":"source:one","rules":[{"id":"extra","kind":"grant","target":"fixture:rule:extra"}]},
            {"id":"fixture:switch:none","name":"No-op Switch","type":"switch","ruleset":"DND5E5","source":"source:one","rules":[]},
            {"id":"fixture:rule:extra","name":"Extra Option","type":"rule","ruleset":"DND5E5","source":"source:one","optionDefault":false,"rules":[{"id":"detail","kind":"selection","options":{"ids":["fixture:answer:extra"]}}]},
            {"id":"fixture:rule:default-on","name":"Default-on Option","type":"rule","ruleset":"DND5E5","source":"source:one","optionDefault":true,"rules":[]},
            {"id":"fixture:rule:default-off","name":"Default-off Option","type":"rule","ruleset":"DND5E5","source":"source:one","rules":[]},
            {"id":"fixture:answer:extra","name":"Extra Answer","type":"answer","ruleset":"DND5E5","source":"source:one","rules":[{"id":"points","kind":"statistic","target":{"subject":"character","statistic":"probe.points"},"operation":"increase","value":64}]}
          ]
        }
        """;

    private sealed class UnsupportedComposition : ICharacterComposition
    {
    }
}

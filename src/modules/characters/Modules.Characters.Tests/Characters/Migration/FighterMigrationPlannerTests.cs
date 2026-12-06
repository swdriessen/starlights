using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building.Migration;
using Starlights.RuleSets.DND5E5.Abilities;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Building.Migration;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters.Migration;

[TestClass]
public sealed class FighterMigrationPlannerTests
{
    internal static readonly ImmutableArray<byte> SourceBytes = Bytes("srd-5.2.1-reference.json");
    internal static readonly ImmutableArray<byte> TargetBytes = Bytes("srd-5.2.1-f05-1.3.0.json");
    internal static readonly FighterMigrationArtifacts Artifacts = FighterMigrationArtifacts.Verify(SourceBytes, TargetBytes);

    [TestMethod]
    [DataRow(null, false, 0)]
    [DataRow(null, false, 1)]
    [DataRow(14, false, 0)]
    [DataRow(14, false, 1)]
    [DataRow(14, false, 2)]
    [DataRow(14, true, 0)]
    [DataRow(14, true, 1)]
    [DataRow(14, true, 2)]
    public async Task RealPlanner_PreservesMasteryAndReportsEveryNativeAndPendingIssue(int? input, bool inactive, int mastery)
    {
        var context = Context(input, inactive, mastery);
        var registration = FighterMigrationRegistration.CreateVerified(SourceBytes, TargetBytes);
        var plan = await registration.Planner.PlanAsync(context, SourceBytes, TargetBytes, CancellationToken.None);

        plan.Composition.Should().NotBeNull();
        plan.Issues.Should().NotContain(issue => issue.Blocking);
        registration.DetailValidator.IsAllowed(plan.Preview!).Should().BeTrue();
        AssertCoverage(plan);
        var facts = BuildRules.Facts(plan.Composition!);
        facts.Advancement!.ClassChoices.Count.Should().Be(mastery == 0 ? 0 : 1);
        if (input is null || inactive)
        {
            plan.Issues.Should().Contain(issue => issue.Code == "migration.hp-pending"
                && issue.Path == "Target.Composition#/Facts/Advancement/MigrationBaseline");
        }
        if (input is null)
        {
            plan.Issues.Should().Contain(issue => issue.Code == "constitution-input-absent"
                && issue.Path == "Target.Composition#/Facts/Inputs/constitution");
        }
        if (inactive)
        {
            plan.Issues.Should().Contain(issue => issue.Code == "fighter-context-unavailable"
                && issue.Path == "Target.Composition#/Facts/Advancement/Entries/0/Active");
        }
        if (!inactive && mastery != 2)
        {
            plan.Issues.Should().Contain(issue => issue.Code == "decision.missing"
                && issue.Path.StartsWith("Target.Composition#/Facts/Advancement/ClassChoices", StringComparison.Ordinal));
        }
        if (inactive && mastery == 1)
        {
            plan.Issues.Should().Contain(issue => issue.Code == "decision.unavailable"
                && issue.Path == "Target.Composition#/Facts/Advancement/ClassChoices/0");
        }
    }

    [TestMethod]
    [DataRow("standard-array")]
    [DataRow("application-rolls")]
    [DataRow("physical-dice")]
    [DataRow("point-buy")]
    public async Task GenerationMethodOrderedHistoryAndPartialInputsArePreserved(string method)
    {
        var context = Context(14);
        var original = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(context.Source.Composition));
        var generation = new AbilityGeneration(method,
            Enumerable.Range(0, 6).Select(_ => new AbilityRoll([6, 5, 3, 1])).ToArray());
        var facts = new BuildFacts(original.Choices, original.Inputs, [], null, null, abilityGeneration: generation);
        var source = new CharacterComposition(new("awaiting-choices"), facts);
        var plan = await Plan(WithJson(context, JsonSerializer.Serialize(source)));

        plan.Composition.Should().NotBeNull();
        var target = BuildRules.Facts(plan.Composition!);
        JsonSerializer.Serialize(target.AbilityGeneration).Should().Be(JsonSerializer.Serialize(generation));
        target.Inputs.Should().ContainSingle().Which.Key.Should().Be("constitution");
        target.Advancement!.MigrationBaseline!.Resolution!.BaselineBase.Should().Be(12);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task IndependentReceiptHistory_IsNeverRepricedOrRebuiltFromCurrentChoice(bool currencyOnly)
    {
        var context = Context(14);
        var original = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(context.Source.Composition));
        var receipt = new EquipmentReceipt(FighterMigrationArtifacts.Root + "/class/" + FighterMigrationArtifacts.Fighter + "/equipment",
            currencyOnly ? "srd521:fighter-package:c" : "srd521:fighter-package:a", 47,
            currencyOnly ? [] : [new OwnedItem("owned-retained", "srd521:item:greatsword", 3)]);
        var facts = new BuildFacts(original.Choices, original.Inputs, [receipt], null, null);
        var plan = await Plan(WithJson(context, JsonSerializer.Serialize(new CharacterComposition(new("awaiting-choices"), facts))));

        plan.Composition.Should().NotBeNull();
        JsonSerializer.Serialize(BuildRules.Facts(plan.Composition!).Receipts).Should().Be(JsonSerializer.Serialize(facts.Receipts));
        plan.Issues.Should().NotContain(issue => issue.Blocking);
    }

    [TestMethod]
    [DataRow(-1, "source.class-authority-unknown")]
    [DataRow(1, "source.class-authority-mixed")]
    public async Task ProtectedAuthorityCannotBeInferredFromComposition(int count, string reason)
    {
        var context = Context(14) with { Source = Context(14).Source with { LegacyClassCount = count } };
        AssertBlocked(await Plan(context), reason, "Source#/LegacyClassCount", "unresolved");
    }

    [TestMethod]
    public async Task AbsentRoot_IsNotApplicable_NotAFabricatedMigration()
    {
        var context = Context(14);
        var json = JsonNode.Parse(context.Source.Composition)!;
        json["Facts"]!["Choices"]!.AsObject().Clear();
        AssertBlocked(await Plan(WithJson(context, json.ToJsonString())), "source.fighter-root-absent",
            "Source.Composition#/Facts/Choices/" + FighterMigrationPath.Token(FighterMigrationArtifacts.Root + "/class"), "not-applicable");
    }

    [TestMethod]
    public async Task FabricatedEmptyOrigin_PreservesExactOwnerPointerButNeverLeaksItIntoDetail()
    {
        var context = Context(14);
        const string key = "private/a~b[é]#x";
        var json = JsonNode.Parse(context.Source.Composition)!;
        json["Facts"]!["Choices"]![key] = new JsonArray();
        var plan = await Plan(WithJson(context, json.ToJsonString()));

        AssertBlocked(plan, "source.origin-undeclared", "Source.Composition#/Facts/Choices/private~1a~0b[é]#x", "unresolved");
        plan.Preview!.Detail.GetRawText().Should().NotContain("private");
        plan.Preview.Detail.GetRawText().Should().NotContain("Source.Composition#");
    }

    [TestMethod]
    [DataRow("unknown", "source.answer-undeclared", "/1")]
    [DataRow("duplicate", "source.answer-duplicate", "/1")]
    [DataRow("count", "source.answer-count-invalid", "")]
    public async Task MasteryAnswerDiagnosticsRetainActualIndex(string mode, string reason, string suffix)
    {
        var context = Context(14, mastery: 2);
        var json = JsonNode.Parse(context.Source.Composition)!;
        var key = FighterMigrationArtifacts.Root + "/class/" + FighterMigrationArtifacts.Fighter + "/masteries";
        json["Facts"]!["Choices"]![key] = mode switch
        {
            "unknown" => new JsonArray("srd521:mastery:javelin", "fabricated"),
            "duplicate" => new JsonArray("srd521:mastery:javelin", "srd521:mastery:javelin"),
            _ => new JsonArray("srd521:mastery:javelin", "srd521:mastery:flail", "srd521:mastery:greatsword", "fabricated")
        };
        AssertBlocked(await Plan(WithJson(context, json.ToJsonString())), reason,
            "Source.Composition#/Facts/Choices/" + FighterMigrationPath.Token(key) + suffix, "unresolved");
    }

    [TestMethod]
    [DataRow("Advancement")]
    [DataRow("WieldIntents")]
    public async Task ExplicitNullExtension_MatchesProductionDecoderInvalidContractAtExactField(string field)
    {
        var context = Context(14);
        var node = JsonNode.Parse(context.Source.Composition)!;
        node["Facts"]![field] = null;
        var json = node.ToJsonString();
        Action decode = () => new Ruleset().DeserializePersistedComposition(json);
        decode.Should().Throw<JsonException>();

        var plan = await Plan(WithJson(context, json));

        AssertBlocked(plan, "source.contract-invalid", "Source.Composition#/Facts/" + field, "invalid");
        plan.Issues[0].Code.Should().Be("source-validation-invalid");
    }

    [TestMethod]
    [DataRow("Advancement", "source.advancement-origin-unsupported")]
    [DataRow("WieldIntents", "source.wield-origin-unsupported")]
    public async Task DecoderValidUnsupportedExtensions_RemainUnresolvedWithoutMigration(string field, string reason)
    {
        var context = Context(14);
        var node = JsonNode.Parse(context.Source.Composition)!;
        var candidate = Candidate(context);
        var target = JsonNode.Parse(JsonSerializer.Serialize(candidate.Composition, candidate.Composition.GetType()))!;
        node["Facts"]![field] = target["Facts"]![field]!.DeepClone();
        var json = node.ToJsonString();
        new Ruleset().DeserializePersistedComposition(json).Should().NotBeNull();

        AssertBlocked(await Plan(WithJson(context, json)), reason, "Source.Composition#/Facts/" + field, "unresolved");
    }

    [TestMethod]
    public async Task InvalidNullTakesPrecedenceOverEarlierDecoderValidUnsupportedExtension()
    {
        var context = Context(14);
        var node = JsonNode.Parse(context.Source.Composition)!;
        var candidate = Candidate(context);
        var target = JsonNode.Parse(JsonSerializer.Serialize(candidate.Composition, candidate.Composition.GetType()))!;
        node["Facts"]!["Advancement"] = target["Facts"]!["Advancement"]!.DeepClone();
        node["Facts"]!["WieldIntents"] = null;

        AssertBlocked(await Plan(WithJson(context, node.ToJsonString())), "source.contract-invalid",
            "Source.Composition#/Facts/WieldIntents", "invalid");
    }

    [TestMethod]
    [DataRow("Advancement", "[]", "/Facts/Advancement")]
    [DataRow("Advancement", "true", "/Facts/Advancement")]
    [DataRow("Advancement", "\"invalid\"", "/Facts/Advancement")]
    [DataRow("Advancement", "{}", "/Facts/Advancement")]
    [DataRow("Advancement", "{\"Version\":\"4\"}", "/Facts/Advancement/Version")]
    [DataRow("Advancement", "{\"Version\":4,\"Entries\":{},\"ClassChoices\":[],\"HitPointGains\":[],\"AbilityIncreases\":[]}", "/Facts/Advancement/Entries")]
    [DataRow("Advancement", "{\"Version\":4,\"Entries\":[7],\"ClassChoices\":[],\"HitPointGains\":[],\"AbilityIncreases\":[]}", "/Facts/Advancement/Entries/0")]
    [DataRow("Advancement", "{\"Version\":4,\"Entries\":[],\"ClassChoices\":[7],\"HitPointGains\":[],\"AbilityIncreases\":[]}", "/Facts/Advancement/ClassChoices/0")]
    [DataRow("Advancement", "{\"Version\":4,\"Entries\":[],\"ClassChoices\":[],\"HitPointGains\":[7],\"AbilityIncreases\":[]}", "/Facts/Advancement/HitPointGains/0")]
    [DataRow("Advancement", "{\"Version\":4,\"Entries\":[],\"ClassChoices\":[],\"HitPointGains\":[],\"AbilityIncreases\":[],\"Private\":true}", "/Facts/Advancement/Private")]
    [DataRow("Advancement", "{\"Version\":5,\"Version\":4}", "/Facts/Advancement")]
    [DataRow("Advancement", "{\"Version\":4,\"\\u0056ersion\":5}", "/Facts/Advancement")]
    [DataRow("Advancement", "{\"Version\":99,\"Entries\":[],\"ClassChoices\":[],\"HitPointGains\":[],\"AbilityIncreases\":[]}", "/Facts/Advancement")]
    [DataRow("WieldIntents", "{}", "/Facts/WieldIntents")]
    [DataRow("WieldIntents", "false", "/Facts/WieldIntents")]
    [DataRow("WieldIntents", "\"invalid\"", "/Facts/WieldIntents")]
    [DataRow("WieldIntents", "[7]", "/Facts/WieldIntents/0")]
    [DataRow("WieldIntents", "[{\"OwnedItemId\":7,\"HandIds\":[\"hand\"]}]", "/Facts/WieldIntents/0/OwnedItemId")]
    [DataRow("WieldIntents", "[{\"OwnedItemId\":\"owned\",\"HandIds\":{}}]", "/Facts/WieldIntents/0/HandIds")]
    [DataRow("WieldIntents", "[{\"OwnedItemId\":\"owned\",\"HandIds\":[7]}]", "/Facts/WieldIntents/0/HandIds/0")]
    [DataRow("WieldIntents", "[{\"OwnedItemId\":\"owned\",\"HandIds\":[\"hand\"],\"Private\":true}]", "/Facts/WieldIntents/0/Private")]
    [DataRow("WieldIntents", "[{\"OwnedItemId\":\"owned\",\"HandIds\":[\"hand\"],\"Private/Unknown~\":true}]", "/Facts/WieldIntents/0/Private~1Unknown~0")]
    [DataRow("WieldIntents", "[null]", "/Facts/WieldIntents")]
    [DataRow("WieldIntents", "[{\"OwnedItemId\":null,\"HandIds\":[\"hand\"]}]", "/Facts/WieldIntents")]
    [DataRow("WieldIntents", "[{\"OwnedItemId\":\"owned\",\"HandIds\":null}]", "/Facts/WieldIntents")]
    [DataRow("WieldIntents", "[{\"OwnedItemId\":\"owned\",\"HandIds\":[]}]", "/Facts/WieldIntents")]
    [DataRow("WieldIntents", "[{\"OwnedItemId\":\"owned\",\"HandIds\":[\"a\",\"b\",\"c\"]}]", "/Facts/WieldIntents")]
    [DataRow("WieldIntents", "[{\"OwnedItemId\":\"owned\",\"HandIds\":[\"a\",\"a\"]}]", "/Facts/WieldIntents")]
    [DataRow("WieldIntents", "[{\"OwnedItemId\":\"owned\",\"HandIds\":[\" \"]}]", "/Facts/WieldIntents")]
    [DataRow("WieldIntents", "[{\"OwnedItemId\":\"owned\",\"HandIds\":[\"a\"]},{\"OwnedItemId\":\"owned\",\"HandIds\":[\"b\"]}]", "/Facts/WieldIntents")]
    public async Task MalformedNonNullExtension_ProductionDecoderBlocksBeforeUnsupportedOrigin(string field, string extension, string pointer)
    {
        var context = Context(14);
        var node = JsonNode.Parse(context.Source.Composition)!;
        node["Facts"]![field] = "__raw_extension__";
        var json = node.ToJsonString().Replace("\"__raw_extension__\"", extension, StringComparison.Ordinal);
        Action decode = () => new Ruleset().Validate(new Ruleset().DeserializePersistedComposition(json));
        var exception = decode.Should().Throw<Exception>().Which;
        (exception is JsonException or InvalidSavedBuildCompositionException).Should().BeTrue();

        var plan = await Plan(WithJson(context, json));

        AssertBlocked(plan, "source.contract-invalid", "Source.Composition#" + pointer, "invalid");
        plan.Issues[0].Code.Should().Be("source-validation-invalid");
        plan.Preview!.TargetValidation.Should().Be("not-evaluated");
        context.Source.Composition.Should().NotBe(json);
    }

    [TestMethod]
    [DataRow("ExpectedSourceRevision", "/Facts/Advancement/MigrationBaseline/Approval/ExpectedSourceRevision")]
    [DataRow("Private", "/Facts/Advancement/MigrationBaseline/Approval/Private")]
    [DataRow("EntryId", "/Facts/Advancement/MigrationBaseline/EntryId")]
    public async Task StrictV5NestedExtension_UsesRealDecoderAndExactNestedLocation(string mutation, string pointer)
    {
        var context = Context(14);
        var node = JsonNode.Parse(context.Source.Composition)!;
        var candidate = Candidate(context).Composition;
        var target = JsonNode.Parse(JsonSerializer.Serialize(candidate, candidate.GetType()))!;
        node["Facts"]!["Advancement"] = target["Facts"]!["Advancement"]!.DeepClone();
        var baseline = node["Facts"]!["Advancement"]!["MigrationBaseline"]!;
        (mutation == "EntryId" ? baseline : baseline["Approval"]!)[mutation] = "invalid";
        var json = node.ToJsonString();
        Action decode = () => new Ruleset().DeserializePersistedComposition(json);
        decode.Should().Throw<JsonException>();

        AssertBlocked(await Plan(WithJson(context, json)), "source.contract-invalid", "Source.Composition#" + pointer, "invalid");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task NonNullMalformedExtension_TakesPrecedenceOverOtherUnsupportedOrigins(bool malformedAdvancement)
    {
        var context = Context(14);
        var node = JsonNode.Parse(context.Source.Composition)!;
        node["Facts"]!["Advancement"] = malformedAdvancement ? new JsonArray() : JsonSerializer.SerializeToNode(FighterAdvancementFacts.EmptySuccessor);
        node["Facts"]!["WieldIntents"] = malformedAdvancement ? new JsonArray() : new JsonObject();
        node["Facts"]!["OptionOverrides"] = new JsonObject { ["unknown-origin"] = true };

        AssertBlocked(await Plan(WithJson(context, node.ToJsonString())), "source.contract-invalid",
            "Source.Composition#/Facts/" + (malformedAdvancement ? "Advancement" : "WieldIntents"), "invalid");
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public async Task DecoderValidLegacyExtensions_RemainUnsupportedAndAreNotUpcastIntoCandidate(int version)
    {
        var context = Context(14);
        var node = JsonNode.Parse(context.Source.Composition)!;
        node["Facts"]!["Advancement"] = JsonSerializer.SerializeToNode(version == 1
            ? FighterAdvancementFacts.Empty : new FighterAdvancementFacts(version, [], [], [], []));
        node["Facts"]!["WieldIntents"] = new JsonArray();
        var json = node.ToJsonString();
        var decoded = new Ruleset().DeserializePersistedComposition(json);
        new Ruleset().Validate(decoded);
        var before = JsonSerializer.Serialize(decoded, decoded.GetType());

        AssertBlocked(await Plan(WithJson(context, json)), "source.advancement-origin-unsupported",
            "Source.Composition#/Facts/Advancement", "unresolved");
        node.ToJsonString().Should().Be(json);
        JsonSerializer.Serialize(decoded, decoded.GetType()).Should().Be(before);
    }

    [TestMethod]
    [DataRow("duplicate", "source.member-duplicate", "/Facts/Inputs")]
    [DataRow("escaped-duplicate", "source.member-duplicate", "/Facts/Inputs")]
    [DataRow("unknown", "source.contract-invalid", "/Facts/Private")]
    [DataRow("null", "source.contract-invalid", "/Facts/Inputs")]
    [DataRow("malformed", "source.payload-malformed", "")]
    [DataRow("total", "source.contract-invalid", "/Facts/AbilityGeneration/Rolls/0/Total")]
    public async Task StrictSourceWalkLocalizesInvalidFieldsBeforeProductionDecoder(string mode, string reason, string pointer)
    {
        var context = Context(14);
        var json = JsonNode.Parse(context.Source.Composition)!;
        var text = context.Source.Composition;
        switch (mode)
        {
            case "duplicate":
                text = text.Replace("\"Inputs\":", "\"Inputs\":{},\"Inputs\":", StringComparison.Ordinal);
                break;
            case "escaped-duplicate":
                text = text.Replace("\"Inputs\":", "\"\\u0049nputs\":{},\"Inputs\":", StringComparison.Ordinal);
                break;
            case "unknown":
                json["Facts"]!["Private"] = "secret";
                text = json.ToJsonString();
                break;
            case "null":
                json["Facts"]!["Inputs"] = null;
                text = json.ToJsonString();
                break;
            case "total":
                json["Facts"]!["AbilityGeneration"] = JsonNode.Parse(
                    """{"Method":"physical-dice","Rolls":[{"Dice":[6,5,4,1],"Total":0},{"Dice":[6,5,4,1]},{"Dice":[6,5,4,1]},{"Dice":[6,5,4,1]},{"Dice":[6,5,4,1]},{"Dice":[6,5,4,1]}]}""");
                text = json.ToJsonString();
                break;
            default:
                text = "{";
                break;
        }
        AssertBlocked(await Plan(WithJson(context, text)), reason, "Source.Composition#" + pointer, "invalid");
    }

    [TestMethod]
    public async Task VerifiedRegistrationAndEveryExecutionRejectDifferentActualBytesAndMetadata()
    {
        var altered = ImmutableArray.CreateRange(TargetBytes.Add((byte)' ').ToArray());
        Action register = () => FighterMigrationRegistration.CreateVerified(SourceBytes, altered);
        register.Should().Throw<InvalidOperationException>();
        var registration = FighterMigrationRegistration.CreateVerified(SourceBytes, TargetBytes);
        AssertBlocked(await registration.Planner.PlanAsync(Context(14), SourceBytes, altered, CancellationToken.None),
            "artifact.target-digest-mismatch", "Artifacts.Target#/Sha256", "unresolved");
        AssertBlocked(await Plan(Context(14) with { SourceArtifactSha256 = new string('B', 64) }),
            "artifact.source-digest-mismatch", "Artifacts.Source#/Sha256", "unresolved");
    }

    [TestMethod]
    public async Task UnchosenOrdinaryIncreaseDecision_DoesNotInventEffectiveInputOrDependency()
    {
        var context = Context(14);
        var node = JsonNode.Parse(context.Source.Composition)!;
        node["Facts"]!["Choices"]![FighterMigrationArtifacts.Root + "/background"] = new JsonArray("srd521:background:soldier");
        context = WithJson(context, node.ToJsonString());
        var source = new Ruleset().DeserializePersistedComposition(context.Source.Composition);
        var sourceView = new BuildRules(Artifacts.Source, FighterMigrationArtifacts.SourceBinding).View(source);
        ConstitutionInputEvaluation.Evaluate(BuildRules.Facts(source).Inputs, sourceView, []).State.Should().Be("valid");

        var plan = await Plan(context);

        plan.Composition.Should().NotBeNull();
        var baseline = BuildRules.Facts(plan.Composition!).Advancement!.MigrationBaseline!;
        baseline.Status.Should().Be(FighterMigrationBaselineStatus.Resolved);
        baseline.Resolution!.BaselineBase.Should().Be(12);
        baseline.Resolution.EffectiveConstitutionScore.Should().Be(14);
        baseline.PendingReasonsAtApproval.Should().BeEmpty();
        plan.Issues.Should().NotContain(issue => issue.Blocking);
        plan.Issues.Should().Contain(issue => issue.Code == "decision.missing"
            && issue.Path.EndsWith("~1ability-increases", StringComparison.Ordinal));
        AssertCoverage(plan);
    }

    [TestMethod]
    public void ThreeWayCrosswalk_UnknownTargetIsNotDifferentDeterminateTarget()
    {
        var context = Context(14);
        var candidate = Candidate(context);
        var target = candidate.Calculation.Evaluation;
        var source = new ConstitutionInputEvaluation("valid", 14, false, null, 14, 2, [], []);
        FighterMigrationCandidateBuilder.ValidateConstitutionCrosswalk(source, target);
        FighterMigrationCandidateBuilder.ValidateConstitutionCrosswalk(source,
            target with { InputState = "indeterminate", EffectiveState = "indeterminate", Score = null, Modifier = null });
        Action different = () => FighterMigrationCandidateBuilder.ValidateConstitutionCrosswalk(source, target with { Score = 16, Modifier = 3 });
        different.Should().Throw<FighterMigrationPlanRejectedException>().Which.Diagnostic.Reason.Should().Be("target.constitution-effect-changed");
        Action raw = () => FighterMigrationCandidateBuilder.ValidateConstitutionCrosswalk(source, target with { RawInput = 12 });
        raw.Should().Throw<FighterMigrationPlanRejectedException>().Which.Diagnostic.Reason.Should().Be("target.constitution-input-changed");
        FighterMigrationCandidateBuilder.ValidateConstitutionCrosswalk(source with { State = "absent", RawInput = null, IsFallback = true }, target);
        target.SameEvaluation(target with { InputState = "indeterminate", EffectiveState = "indeterminate", Score = null, Modifier = null })
            .Should().BeFalse();
        target.SameEvaluation(target with { ContributingSources = ["fabricated"] }).Should().BeFalse();
    }

    [TestMethod]
    public async Task InitialKnownFinalUnknown_UsesRealPlannerEvaluatorStrictDecoderAndValidateCompleted_RejectsChangedBinding()
    {
        var context = Context(14);
        var plan = await Plan(context);
        plan.Composition.Should().NotBeNull();
        var candidate = Candidate(context);
        JsonSerializer.Serialize(plan.Composition, plan.Composition!.GetType())
            .Should().Be(JsonSerializer.Serialize(candidate.Composition, candidate.Composition.GetType()));
        candidate.Calculation.Evaluation.Eligible.Should().BeTrue();
        candidate.Calculation.Evaluation.Score.Should().Be(14);
        var rules = new BuildRules(Artifacts.Target, FighterMigrationArtifacts.TargetBinding);
        // A real supported edit clears the raw input. No fabricated evaluator record,
        // alternate decoder, modified artifact or calculation override participates.
        var changed = rules.AssignAbilities(plan.Composition, new Dictionary<string, int>());
        var decoded = new Ruleset().DeserializePersistedComposition(JsonSerializer.Serialize(changed, changed.GetType()));
        rules.Validate(decoded);
        var facts = BuildRules.Facts(decoded);
        var view = rules.View(decoded);
        var evaluated = ConstitutionEvaluation.FromView(candidate.Calculation.Root,
            BuildEvaluationIntent.FromCompositionFacts(facts, facts.SourceIds!), view,
            FighterMigrationCandidateBuilder.Provider(Artifacts).UnresolvedConstitutionDependencies(facts));
        evaluated.IsFallback.Should().BeTrue();
        evaluated.RawInput.Should().BeNull();
        evaluated.EffectiveState.Should().Be("indeterminate");
        evaluated.Eligible.Should().BeFalse();
        candidate.Baseline.HasSameProvenance(facts.Advancement!.MigrationBaseline!).Should().BeTrue();

        Action validate = () => FighterMigrationCandidateBuilder.ValidateCompleted(context, Artifacts,
            candidate.Calculation, candidate.Baseline, decoded);

        var failure = validate.Should().Throw<FighterMigrationPlanRejectedException>().Which.Diagnostic;
        // Canonical raw preservation is checked before evaluation equality. Do not
        // reorder/disable this stronger guard merely to hit a later mismatch branch.
        failure.Reason.Should().Be("target.input-binding-mismatch");
        failure.Path.Should().Be("Target.Composition#/Facts/Inputs/constitution");
        BuildRules.Facts(candidate.Composition).Inputs["constitution"].Should().Be(14);
        candidate.Baseline.Resolution!.BaselineBase.Should().Be(12);
    }

    [TestMethod]
    public void CompleteCandidateBindingDetectsActualChangedFact_WithoutAlternateDecoderOrTrustFlag()
    {
        var context = Context(14);
        var candidate = Candidate(context);
        var changed = new BuildRules(Artifacts.Target, FighterMigrationArtifacts.TargetBinding).AssignAbilities(
            candidate.Composition, new Dictionary<string, int> { ["constitution"] = 12 });
        Action validate = () => FighterMigrationCandidateBuilder.ValidateCompleted(context, Artifacts,
            candidate.Calculation, candidate.Baseline, changed);

        var failure = validate.Should().Throw<FighterMigrationPlanRejectedException>().Which.Diagnostic;
        failure.Reason.Should().Be("target.input-binding-mismatch");
        failure.Path.Should().Be("Target.Composition#/Facts/Inputs/constitution");
    }

    [TestMethod]
    [DataRow("omitted")]
    [DataRow("index")]
    [DataRow("message")]
    [DataRow("subject")]
    [DataRow("readiness")]
    [DataRow("severity")]
    public void FinalPreviewProjectionRejectsOmittedOrMismatchedActualIssueAndCandidate(string mutation)
    {
        var candidate = Candidate(Context(14));
        var issues = FighterMigrationPreviewBuilder.Native(candidate);
        var preview = FighterMigrationPreviewBuilder.Create("applicable", "valid", issues, candidate);
        var node = JsonNode.Parse(preview.Detail.GetRawText())!;
        switch (mutation)
        {
            case "omitted": node["IssueSummaries"]!.AsArray().RemoveAt(0); break;
            case "index": node["IssueSummaries"]![0]!["IssueIndex"] = 9; break;
            case "message": node["IssueSummaries"]![0]!["Message"] = "private arbitrary text"; break;
            case "subject": node["IssueSummaries"]![0]!["Subject"]!["Id"] = "fabricated"; break;
            case "readiness": node["CandidateReadiness"]!["BuildComplete"] = !candidate.View.BuildComplete; break;
            case "severity": node["IssueSummaries"]![0]!["Blocking"] = true; break;
        }
        Action validate = () => FighterMigrationPreviewBuilder.ValidateProjection(
            preview with { Detail = JsonSerializer.SerializeToElement(node) }, issues, candidate);
        validate.Should().Throw<FighterMigrationPlanRejectedException>();
    }

    [TestMethod]
    [DataRow("unknown")]
    [DataRow("duplicate")]
    [DataRow("escaped-duplicate")]
    [DataRow("private")]
    [DataRow("wrong-pin")]
    public async Task IndependentDetailValidatorRejectsNonAllowlistedOrAmbiguousPayload(string mutation)
    {
        var plan = await Plan(Context(null));
        var preview = plan.Preview!;
        var node = JsonNode.Parse(preview.Detail.GetRawText())!;
        var text = preview.Detail.GetRawText();
        switch (mutation)
        {
            case "duplicate": text = text.Replace("\"SchemaVersion\":1", "\"SchemaVersion\":1,\"SchemaVersion\":1", StringComparison.Ordinal); break;
            case "escaped-duplicate": text = text.Replace("\"SchemaVersion\":1", "\"SchemaVersion\":1,\"\\u0053chemaVersion\":1", StringComparison.Ordinal); break;
            case "unknown": node["Unknown"] = true; text = node.ToJsonString(); break;
            case "private": node["IssueSummaries"]![0]!["Path"] = "private"; text = node.ToJsonString(); break;
            case "wrong-pin": node["Target"]!["PackVersion"] = "other"; text = node.ToJsonString(); break;
        }
        using var document = JsonDocument.Parse(text);
        new FighterMigrationPreviewDetailValidator().IsAllowed(preview with { Detail = document.RootElement }).Should().BeFalse();
    }

    internal static CharacterMigrationPlanningContext Context(int? input, bool inactive = false, int mastery = 0)
    {
        var choices = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [FighterMigrationArtifacts.Root + "/class"] = [FighterMigrationArtifacts.Fighter]
        };
        if (mastery != 0)
        {
            choices[FighterMigrationArtifacts.Root + "/class/" + FighterMigrationArtifacts.Fighter + "/masteries"] =
                mastery == 1 ? [] : ["srd521:mastery:javelin", "srd521:mastery:flail"];
        }
        var composition = new CharacterComposition(new("awaiting-choices"),
            new(choices, input.HasValue ? new Dictionary<string, int> { ["constitution"] = input.Value } : new(), [], null, null,
                sourceIds: inactive ? [] : null));
        var source = new CharacterMigrationSource
        {
            CharacterId = Guid.Parse("12345678-1234-1234-1234-1234567890ab"),
            OwnerId = Guid.Parse("11111111-1111-1111-1111-111111111111"), RulesetId = "DND5E5",
            Content = FighterMigrationArtifacts.SourceBinding, Name = "Private source name", Revision = 6, LegacyClassCount = 0,
            Status = "ready", Composition = JsonSerializer.Serialize(composition)
        };
        return new(source, Guid.Parse("22222222-2222-2222-2222-222222222222"), new string('A', 64),
            FighterMigrationBaseline.SourcePackDigest, FighterMigrationBaseline.TargetPackDigest);
    }

    internal static FighterMigrationCandidateBuilder.Result Candidate(CharacterMigrationPlanningContext context)
    {
        var source = new Ruleset().DeserializePersistedComposition(context.Source.Composition);
        return FighterMigrationCandidateBuilder.Build(context, Artifacts, BuildRules.Facts(source),
            new BuildRules(Artifacts.Source, FighterMigrationArtifacts.SourceBinding).View(source));
    }

    private static Task<CharacterMigrationPlan> Plan(CharacterMigrationPlanningContext context)
    {
        return FighterMigrationRegistration.CreateVerified(SourceBytes, TargetBytes).Planner.PlanAsync(
            context, SourceBytes, TargetBytes, CancellationToken.None);
    }

    private static CharacterMigrationPlanningContext WithJson(CharacterMigrationPlanningContext context, string json)
    {
        return context with { Source = context.Source with { Composition = json } };
    }

    private static void AssertBlocked(CharacterMigrationPlan plan, string reason, string path, string disposition)
    {
        plan.Composition.Should().BeNull();
        plan.Preview!.SourceClassification.Should().Be(disposition);
        plan.Issues.Should().HaveCount(2);
        plan.Issues[1].Code.Should().Be(reason);
        plan.Issues.Should().OnlyContain(issue => issue.Path == path && issue.Blocking);
        new FighterMigrationPreviewDetailValidator().IsAllowed(plan.Preview).Should().BeTrue();
        AssertCoverage(plan);
    }

    private static void AssertCoverage(CharacterMigrationPlan plan)
    {
        var summaries = plan.Preview!.Detail.GetProperty("IssueSummaries").EnumerateArray().ToArray();
        summaries.Should().HaveCount(plan.Issues.Count);
        for (var index = 0; index < summaries.Length; index++)
        {
            summaries[index].GetProperty("IssueIndex").GetInt32().Should().Be(index);
            summaries[index].GetProperty("Code").GetString().Should().Be(plan.Issues[index].Code);
            summaries[index].GetProperty("Blocking").GetBoolean().Should().Be(plan.Issues[index].Blocking);
        }
    }

    private static ImmutableArray<byte> Bytes(string file)
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream($"Starlights.RuleSets.DND5E5.Content.{file}")!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return ImmutableArray.CreateRange(bytes.ToArray());
    }
}

using System.Security.Cryptography;
using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Building.Migration;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters.Migration;

[TestClass]
public sealed class FighterCompletedProjectionFaultTests
{
    [TestMethod]
    public void ValidateCompleted_GenuineUnknownProjectionWithUnchangedBinding_HitsExactEvaluationComparisonGuard()
    {
        var context = FighterMigrationPlannerTests.Context(14);
        var artifacts = FighterMigrationPlannerTests.Artifacts;
        var candidate = FighterMigrationPlannerTests.Candidate(context);
        var fault = new CompletedProjectionFault();
        var before = JsonSerializer.Serialize(candidate.Composition, candidate.Composition.GetType());
        var expectedFrame = InitialHpInputFrameV1.Encode(context, candidate.Calculation.Intent);
        candidate.Calculation.Evaluation.Eligible.Should().BeTrue();

        Action validate = () => FighterMigrationCandidateBuilder.ValidateCompleted(context, artifacts,
            candidate.Calculation, candidate.Baseline, candidate.Composition, fault.Project);

        var diagnostic = validate.Should().Throw<FighterMigrationPlanRejectedException>().Which.Diagnostic;
        diagnostic.Reason.Should().Be("target.constitution-evaluation-mismatch");
        diagnostic.Path.Should().Be("Target.Composition#/Facts/Inputs/constitution");
        fault.Calls.Should().Be(1, "the completed projection is reached only after strict decoding, frame and provenance checks");
        InitialHpInputFrameV1.EncodeCompleted(context, candidate.Calculation.Intent.OriginalSourceSet,
            BuildRules.Facts(fault.ActualDecodedCandidate!)).Should().Equal(expectedFrame);
        var completedEvaluation = ConstitutionEvaluation.FromView(candidate.Calculation.Root,
            BuildEvaluationIntent.FromCompositionFacts(BuildRules.Facts(fault.ActualDecodedCandidate!),
                BuildRules.Facts(fault.ActualDecodedCandidate!).SourceIds!), fault.ReturnedView!, []);
        completedEvaluation.RawInput.Should().Be(14, "the protected bound candidate is unchanged");
        completedEvaluation.IsFallback.Should().BeTrue();
        completedEvaluation.EffectiveState.Should().Be("indeterminate");
        completedEvaluation.Eligible.Should().BeFalse();
        candidate.Baseline.HasSameProvenance(BuildRules.Facts(fault.ActualDecodedCandidate!).Advancement!.MigrationBaseline!).Should().BeTrue();
        JsonSerializer.Serialize(candidate.Composition, candidate.Composition.GetType()).Should().Be(before);
    }

    [TestMethod]
    public async Task RealPlanner_CompletedProjectionDisagreementReturnsOnlyExactBlockingIssues_NoCandidate()
    {
        var fault = new CompletedProjectionFault();
        var source = FighterMigrationPlannerTests.SourceBytes;
        var target = FighterMigrationPlannerTests.TargetBytes;
        var planner = new FighterMigrationPlanner(source, target, fault.Project);

        var plan = await planner.PlanAsync(FighterMigrationPlannerTests.Context(14), source, target, CancellationToken.None);

        fault.Calls.Should().Be(1);
        plan.Composition.Should().BeNull();
        plan.Preview!.SourceClassification.Should().Be("applicable");
        plan.Preview.TargetValidation.Should().Be("unresolved");
        plan.Issues.Select(issue => issue.Code).Should().Equal("target-representation-unresolved", "target.constitution-evaluation-mismatch");
        plan.Issues.Should().OnlyContain(issue => issue.Blocking && issue.Path == "Target.Composition#/Facts/Inputs/constitution");
        new FighterMigrationPreviewDetailValidator().IsAllowed(plan.Preview).Should().BeTrue();
        Convert.ToHexString(SHA256.HashData(source.AsSpan())).Should().Be(FighterMigrationBaseline.SourcePackDigest);
        Convert.ToHexString(SHA256.HashData(target.AsSpan())).Should().Be(FighterMigrationBaseline.TargetPackDigest);
    }

    [TestMethod]
    public async Task IdentityCompletedProjection_PreservesPublicVerifiedPlannerOutputExactly()
    {
        var source = FighterMigrationPlannerTests.SourceBytes;
        var target = FighterMigrationPlannerTests.TargetBytes;
        var context = FighterMigrationPlannerTests.Context(14);
        var registered = FighterMigrationRegistration.CreateVerified(source, target).Planner;
        var projected = new FighterMigrationPlanner(source, target, (rules, composition) => rules.View(composition));
        var expected = await registered.PlanAsync(context, source, target, CancellationToken.None);
        var actual = await projected.PlanAsync(context, source, target, CancellationToken.None);

        actual.Composition.Should().NotBeNull();
        actual.CanonicalMaterial.Should().Be(expected.CanonicalMaterial);
        actual.IdentityMaterial.Should().Be(expected.IdentityMaterial);
        actual.OutcomePayload.Should().Be(expected.OutcomePayload);
        actual.Issues.Should().Equal(expected.Issues);
        JsonSerializer.Serialize(actual.Composition, actual.Composition!.GetType())
            .Should().Be(JsonSerializer.Serialize(expected.Composition, expected.Composition!.GetType()));
    }

    // Explicit test-local fault: real evaluator outputs from a different valid
    // input snapshot are deliberately returned for the unchanged decoded candidate.
    // This is not a production-pair dependency or a fabricated evaluation record.
    private sealed class CompletedProjectionFault
    {
        internal int Calls { get; private set; }
        internal ICharacterComposition? ActualDecodedCandidate { get; private set; }
        internal BuildView? ReturnedView { get; private set; }

        internal BuildView Project(BuildRules rules, ICharacterComposition composition)
        {
            Calls++;
            ActualDecodedCandidate = composition;
            BuildRules.Facts(composition).Inputs["constitution"].Should().Be(14);
            rules.View(composition).Abilities.Single(ability => ability.Id == "constitution").Modifier.Should().Be(2);
            var alternate = rules.AssignAbilities(composition, new Dictionary<string, int>());
            var decodedAlternate = new Ruleset().DeserializePersistedComposition(JsonSerializer.Serialize(alternate, alternate.GetType()));
            rules.Validate(decodedAlternate);
            ReturnedView = rules.View(decodedAlternate);
            var constitution = ReturnedView.Abilities.Single(ability => ability.Id == "constitution");
            constitution.Input.Should().BeNull();
            constitution.IsFallback.Should().BeTrue();
            return ReturnedView;
        }
    }
}

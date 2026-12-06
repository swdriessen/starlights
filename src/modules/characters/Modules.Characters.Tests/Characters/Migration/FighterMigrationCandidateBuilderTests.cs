using System.Collections.Immutable;
using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Migration;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Building.Migration;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters.Migration;

[TestClass]
public sealed class FighterMigrationCandidateBuilderTests
{
    private static readonly FighterMigrationArtifacts _artifacts = FighterMigrationArtifacts.Verify(
        Bytes("srd-5.2.1-reference.json"), Bytes("srd-5.2.1-f05-1.3.0.json"));

    [TestMethod]
    [DataRow(14, false, false, 12)]
    [DataRow(12, true, false, 12)]
    [DataRow(14, true, false, 13)]
    [DataRow(null, false, false, null)]
    [DataRow(null, false, true, null)]
    [DataRow(14, false, true, null)]
    public void CompleteCandidate_UsesGenuineStrictDecoder_AndTruthfulBoundProvenance(
        int? input, bool increase, bool inactive, int? baselineBase)
    {
        var (context, source, sourceView) = Source(input, increase, inactive);
        var result = FighterMigrationCandidateBuilder.Build(context, _artifacts, source, sourceView);
        var baseline = BuildRules.Facts(result.Composition).Advancement!.MigrationBaseline!;
        var reopened = new Ruleset().DeserializePersistedComposition(JsonSerializer.Serialize(result.Composition, result.Composition.GetType()));
        var provider = FighterMigrationCandidateBuilder.Provider(_artifacts);
        provider.ValidatePersistedComposition(reopened, CharacterCompositionValidationContext.Persisted(
            context.Source.CharacterId, context.Source.OwnerId, "DND5E5", FighterMigrationArtifacts.TargetBinding,
            7, FighterMigrationBaseline.TargetPackDigest));

        baseline.Approval.OperationId.Should().Be(context.OperationId);
        baseline.Approval.ExpectedSourceRevision.Should().Be(6);
        baseline.Approval.CommittedTargetRevision.Should().Be(7);
        baseline.Approval.OwnerId.Should().Be(context.Source.OwnerId);
        baseline.HistoricalGainTimeModifier.State.Should().Be(FighterMigrationHistoricalModifierState.Unknown);
        baseline.HistoricalPlayerRawInput.State.Should().Be(FighterMigrationHistoricalPlayerInputState.NotRecorded);
        baseline.HasSameProvenance(BuildRules.Facts(reopened).Advancement!.MigrationBaseline!).Should().BeTrue();
        BuildRules.Facts(reopened).Advancement!.HitPointGains.Should().BeEmpty();
        if (baselineBase.HasValue)
        {
            baseline.Status.Should().Be(FighterMigrationBaselineStatus.Resolved);
            baseline.Resolution!.BaselineBase.Should().Be(baselineBase.Value);
            baseline.Resolution.InputContextSha256.Should().Be(result.InputHash);
            baseline.Resolution.OperationId.Should().Be(context.OperationId);
            baseline.Resolution.Revision.Should().Be(7);
        }
        else
        {
            baseline.Status.Should().Be(FighterMigrationBaselineStatus.Pending);
            baseline.Resolution.Should().BeNull();
            baseline.PendingReasonsAtApproval.Should().NotBeEmpty();
        }
    }

    [TestMethod]
    public void RetryBinding_IsDeterministic_ButNewOperationDoesNotReuseEvaluationAuthority()
    {
        var (context, source, view) = Source(14, true, false);
        var first = FighterMigrationCandidateBuilder.Build(context, _artifacts, source, view);
        var retry = FighterMigrationCandidateBuilder.Build(context, _artifacts, source, view);
        var other = FighterMigrationCandidateBuilder.Build(context with { OperationId = Guid.NewGuid() }, _artifacts, source, view);

        first.InputHash.Should().Be(retry.InputHash);
        first.InputHash.Should().NotBe(other.InputHash);
        first.Baseline.EntryId.Should().Be(other.Baseline.EntryId);
        first.Baseline.BaselineId.Should().Be(other.Baseline.BaselineId);
        JsonSerializer.Serialize(first.Composition, first.Composition.GetType())
            .Should().Be(JsonSerializer.Serialize(retry.Composition, retry.Composition.GetType()));
    }

    [TestMethod]
    public void PendingReopen_ThenAcceptedInput_UsesSeparateLaterResolutionBinding_WithoutMutatingRejectedCandidate()
    {
        var (context, source, view) = Source(null, false, false);
        var migration = FighterMigrationCandidateBuilder.Build(context, _artifacts, source, view);
        var rules = new BuildRules(_artifacts.Target, FighterMigrationArtifacts.TargetBinding);
        var provider = FighterMigrationCandidateBuilder.Provider(_artifacts);
        var before = new Ruleset().DeserializePersistedComposition(JsonSerializer.Serialize(
            migration.Composition, migration.Composition.GetType()));
        var candidate = rules.AssignAbilities(before, new Dictionary<string, int> { ["constitution"] = 14 });
        BuildRules.Facts(before).Advancement!.MigrationBaseline!.Status.Should().Be(FighterMigrationBaselineStatus.Pending);
        BuildRules.Facts(candidate).Advancement!.MigrationBaseline!.Status.Should().Be(FighterMigrationBaselineStatus.Pending);
        var acceptance = EditAcceptanceCandidate.Create(Guid.NewGuid(), 7);
        var accepted = provider.Reconcile(before, candidate, new(CompositionEditKind.AbilityInput, null, acceptance));

        var baseline = BuildRules.Facts(accepted).Advancement!.MigrationBaseline!;
        baseline.EntryId.Should().Be(migration.Baseline.EntryId);
        baseline.Approval.Should().Be(migration.Baseline.Approval);
        baseline.Resolution!.OperationId.Should().Be(acceptance.OperationId);
        baseline.Resolution.Revision.Should().Be(8);
        baseline.Resolution.BaselineBase.Should().Be(12);
        baseline.Resolution.InputContextSha256.Should().NotBe(migration.InputHash);
        BuildRules.Facts(before).Advancement!.MigrationBaseline!.Resolution.Should().BeNull();
    }

    private static (CharacterMigrationPlanningContext Context, BuildFacts Facts, BuildView View) Source(
        int? constitution, bool increase, bool inactive)
    {
        var choices = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [FighterMigrationArtifacts.Root + "/class"] = new[] { FighterMigrationArtifacts.Fighter }
        };
        if (increase)
        {
            choices[FighterMigrationArtifacts.Root + "/background"] = ["srd521:background:soldier"];
            choices[FighterMigrationArtifacts.Root + "/background/srd521:background:soldier/ability-increases"] =
                ["srd521:soldier-increases:con-str"];
        }
        var facts = new BuildFacts(choices, constitution.HasValue
            ? new Dictionary<string, int> { ["constitution"] = constitution.Value } : new Dictionary<string, int>(),
            [], null, null, sourceIds: inactive ? [] : null);
        var composition = new CharacterComposition(new("awaiting-choices"), facts);
        var source = new CharacterMigrationSource
        {
            CharacterId = Guid.NewGuid(), OwnerId = Guid.NewGuid(), RulesetId = "DND5E5",
            Content = FighterMigrationArtifacts.SourceBinding, Name = "Synthetic planner fixture",
            Revision = 6, Status = "ready", LegacyClassCount = 0, Composition = JsonSerializer.Serialize(composition)
        };
        var context = new CharacterMigrationPlanningContext(source, Guid.NewGuid(), new string('A', 64),
            FighterMigrationBaseline.SourcePackDigest, FighterMigrationBaseline.TargetPackDigest);
        var rules = new BuildRules(_artifacts.Source, FighterMigrationArtifacts.SourceBinding);
        rules.Validate(composition);
        return (context, facts, rules.View(composition));
    }

    private static ImmutableArray<byte> Bytes(string file)
    {
        using var source = typeof(Ruleset).Assembly.GetManifestResourceStream($"Starlights.RuleSets.DND5E5.Content.{file}")!;
        using var bytes = new MemoryStream();
        source.CopyTo(bytes);
        return ImmutableArray.CreateRange(bytes.ToArray());
    }
}

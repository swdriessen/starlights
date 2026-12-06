using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Migration;

namespace Starlights.RuleSets.DND5E5.Building.Migration;

internal sealed class FighterMigrationPlanner(ImmutableArray<byte> registeredSource, ImmutableArray<byte> registeredTarget,
    Func<BuildRules, ICharacterComposition, BuildView>? completedProjection = null)
    : ICharacterMigrationPlanner
{
    public CharacterMigrationPair Pair => FighterMigrationArtifacts.Pair;

    public Task<CharacterMigrationPlan> PlanAsync(CharacterMigrationPlanningContext context,
        ImmutableArray<byte> sourceArtifact, ImmutableArray<byte> targetArtifact, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (sourceArtifact.IsDefaultOrEmpty || !sourceArtifact.AsSpan().SequenceEqual(registeredSource.AsSpan())
            || context.SourceArtifactSha256 != FighterMigrationBaseline.SourcePackDigest)
        {
            return Task.FromResult(Blocked(new("source-artifact-untrusted", "artifact.source-digest-mismatch", "Artifacts.Source#/Sha256"),
                "unresolved", "not-evaluated"));
        }
        if (targetArtifact.IsDefaultOrEmpty || !targetArtifact.AsSpan().SequenceEqual(registeredTarget.AsSpan())
            || context.TargetArtifactSha256 != FighterMigrationBaseline.TargetPackDigest)
        {
            return Task.FromResult(Blocked(new("target-artifact-untrusted", "artifact.target-digest-mismatch", "Artifacts.Target#/Sha256"),
                "unresolved", "not-evaluated"));
        }
        var artifacts = FighterMigrationArtifacts.Verify(sourceArtifact, targetArtifact);
        var source = context.Source;
        if (source.CharacterId == Guid.Empty || source.OwnerId == Guid.Empty || context.OperationId == Guid.Empty
            || source.Revision is < 0 or long.MaxValue || !FighterAdvancementReferenceValidator.IsSha256(context.SourceStateSha256))
        {
            return Task.FromResult(Blocked(new("source-validation-invalid", "source.contract-invalid", "Source#"),
                "invalid", "not-evaluated"));
        }
        var schema = FighterSourceSchema.Check(source.Composition);
        if (schema is not null)
        {
            return Task.FromResult(Blocked(schema, schema.Category == "source-validation-invalid" ? "invalid" : "unresolved", "not-evaluated"));
        }
        var authority = new SourceClassAuthority(source.OwnerId, source.CharacterId, source.LegacyClassCount switch
        {
            0 => SourceClassOrigin.CompositionOnly,
            > 0 => SourceClassOrigin.Mixed,
            _ => SourceClassOrigin.Unknown
        });
        var classified = FighterSourceClassifier.Classify(source.OwnerId, source.CharacterId, authority, source.Content,
            artifacts.SourceDocument, source.Composition, Pair.PolicyVersion, source.RulesetId);
        if (classified.Disposition != FighterSourceDisposition.WriterCompatible)
        {
            var disposition = classified.Disposition switch
            {
                FighterSourceDisposition.NotApplicableNoWrite => "not-applicable",
                FighterSourceDisposition.SourceInvalidNoWrite => "invalid",
                _ => "unresolved"
            };
            var category = classified.Disposition switch
            {
                FighterSourceDisposition.NotApplicableNoWrite => "source-not-applicable",
                FighterSourceDisposition.SourceInvalidNoWrite => "source-validation-invalid",
                _ => "source-classification-unresolved"
            };
            return Task.FromResult(Blocked(new(category, classified.Code, classified.Path), disposition, "not-evaluated"));
        }
        var preflight = FighterMigrationPreflight.Check(artifacts, classified.Facts!);
        if (preflight is not null)
        {
            return Task.FromResult(Blocked(preflight, preflight.Category == "target-representation-unresolved" ? "applicable"
                : preflight.Category == "source-validation-invalid" ? "invalid" : "unresolved",
                preflight.Category == "target-representation-unresolved" ? "unresolved" : "not-evaluated"));
        }
        try
        {
            var sourceRules = new BuildRules(artifacts.Source, Pair.Source);
            var sourceComposition = new Rules.Ruleset().DeserializePersistedComposition(source.Composition);
            sourceRules.Validate(sourceComposition);
            var candidate = FighterMigrationCandidateBuilder.Build(context, artifacts, classified.Facts!, sourceRules.View(sourceComposition),
                completedProjection);
            var issues = FighterMigrationPreviewBuilder.Native(candidate);
            var preview = FighterMigrationPreviewBuilder.Create("applicable", "valid", issues, candidate);
            var candidateJson = JsonSerializer.Serialize(candidate.Composition, candidate.Composition.GetType());
            var canonical = JsonSerializer.Serialize(new
            {
                Domain = InitialHpInputFrameV1.Domain, InputContextSha256 = candidate.InputHash,
                CandidateSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(candidateJson))),
                Evaluation = candidate.Calculation.Evaluation, Preview = preview.Detail
            });
            var identity = JsonSerializer.Serialize(new { candidate.Baseline.EntryId, candidate.Baseline.BaselineId });
            return Task.FromResult(new CharacterMigrationPlan(candidate.Composition, issues.Select(issue => issue.Value).ToArray(),
                canonical, identity, preview.Detail.GetRawText()) { Preview = preview });
        }
        catch (FighterMigrationPlanRejectedException rejected)
        {
            return Task.FromResult(Blocked(rejected.Diagnostic, "applicable", "unresolved"));
        }
        catch (Exception exception) when (exception is JsonException or InvalidSavedBuildCompositionException
            or InvalidOperationException or ArgumentException)
        {
            // No guessed location or leaked exception. This scope-level failure remains
            // a localization blocker for implementation review, not permission to migrate.
            return Task.FromResult(Blocked(new("target-representation-unresolved", "target.validation-error", "Target.Composition#"),
                "applicable", "invalid"));
        }
    }

    private static CharacterMigrationPlan Blocked(FighterMigrationDiagnostic diagnostic, string disposition, string validation)
    {
        var issues = FighterMigrationPreviewBuilder.Blocking(diagnostic);
        var preview = FighterMigrationPreviewBuilder.Create(disposition, validation, issues);
        return new(null, issues.Select(issue => issue.Value).ToArray(), preview.Detail.GetRawText(), "no-candidate", preview.Detail.GetRawText())
        {
            Preview = preview
        };
    }
}

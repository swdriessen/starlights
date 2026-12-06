using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Migration;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.RuleSets.DND5E5.Building.Migration;

internal static class FighterMigrationCandidateBuilder
{
    internal sealed record Result(ICharacterComposition Composition, BuildView View,
        FighterMigrationCalculationContext Calculation, FighterMigrationBaseline Baseline, string InputHash);

    internal static Result Build(CharacterMigrationPlanningContext context, FighterMigrationArtifacts artifacts,
        BuildFacts source, BuildView sourceView,
        Func<BuildRules, ICharacterComposition, BuildView>? completedProjection = null)
    {
        var acceptance = EditAcceptanceCandidate.Create(context.OperationId, context.Source.Revision);
        var (entryId, baselineId) = FighterMigrationIdentity.ForCharacter(context.Source.CharacterId);
        var intent = FighterMigrationFactMapper.PrepareKnownSourceIntent(source, entryId);
        var calculation = FighterMigrationCalculationContext.Create(artifacts, intent);
        var evaluated = calculation.Evaluation;
        if (evaluated.RawInput is < 3 or > 18)
        {
            Reject("target.input-unrepresentable", "/Facts/Inputs/constitution");
        }
        var sourceConstitution = ConstitutionInputEvaluation.Evaluate(source.Inputs, sourceView, []);
        ValidateConstitutionCrosswalk(sourceConstitution, evaluated);
        var frame = InitialHpInputFrameV1.Encode(context, intent);
        var hash = InitialHpInputFrameV1.Hash(frame);
        const string sourceMastery = FighterMigrationArtifacts.Root + "/class/" + FighterMigrationArtifacts.Fighter + "/masteries";
        var approval = new FighterMigrationApproval(context.Source.CharacterId, context.Source.OwnerId, acceptance.OperationId,
            acceptance.ExpectedRevision, acceptance.AcceptedRevision,
            new("DND5E5", FighterMigrationArtifacts.SourceBinding, FighterMigrationBaseline.SourcePackDigest),
            new("DND5E5", FighterMigrationArtifacts.TargetBinding, FighterMigrationBaseline.TargetPackDigest),
            context.SourceStateSha256, 1, 1,
            new(evaluated.RawInput.HasValue ? FighterMigrationInputState.Present : FighterMigrationInputState.Absent, evaluated.RawInput),
            new(intent.Entry.Active ? FighterMigrationContextState.Active : FighterMigrationContextState.Invalid,
                intent.Entry.Active ? null : "candidate.source-excluded"),
            new(sourceView.Selections.Any(selection => selection.Id == sourceMastery)
                ? FighterMigrationContextState.Offered : FighterMigrationContextState.Dormant,
                sourceView.Selections.Any(selection => selection.Id == sourceMastery) ? null : "decision.unavailable"),
            intent.OriginalSourceSet, intent.MasteryPresent, sourceMastery,
            FighterChoiceIdentity.Selection(entryId, [intent.Entry.GrantOccurrence, intent.Entry.ClassElementId], "masteries"));
        var reasons = new List<FighterMigrationPendingReason>();
        if (evaluated.RawInput is null)
        {
            reasons.Add(FighterMigrationPendingReason.ConstitutionInputAbsent);
        }
        if (!evaluated.RootActive)
        {
            reasons.Add(FighterMigrationPendingReason.FighterContextUnavailable);
        }
        if (evaluated.RawInput is not null && evaluated.EffectiveState != "determined")
        {
            reasons.Add(FighterMigrationPendingReason.EffectiveConstitutionUndetermined);
        }
        if (!evaluated.Eligible && reasons.Count == 0)
        {
            Reject("target.evaluation-dependency-unsupported", "/Facts/Inputs/constitution");
        }
        var resolution = evaluated.Eligible ? new FighterMigrationResolution(acceptance.OperationId, acceptance.AcceptedRevision,
            evaluated.RawInput!.Value, evaluated.Score!.Value, evaluated.Modifier!.Value, checked(10 + evaluated.Modifier.Value),
            hash, evaluated.ContributingSources, evaluated.SelectedSourceIds) : null;
        var baseline = new FighterMigrationBaseline(entryId, baselineId, FighterMigrationBaselineMethod.StartingMigrationBaseline,
            new(FighterMigrationRuleInputKind.RuleConstant, 10, FighterMigrationRuleInputOrigin.Ruleset),
            new(FighterMigrationHistoricalModifierState.Unknown), new(FighterMigrationHistoricalPlayerInputState.NotRecorded),
            evaluated.Eligible ? FighterMigrationBaselineStatus.Resolved : FighterMigrationBaselineStatus.Pending,
            approval, reasons, resolution);
        baseline.Validate();
        var candidate = new CharacterComposition(new("awaiting-choices"), FighterMigrationFactMapper.CompletePreparedCandidate(intent, baseline));
        return ValidateCompleted(context, artifacts, calculation, baseline, candidate, completedProjection);
    }

    internal static void ValidateConstitutionCrosswalk(ConstitutionInputEvaluation source, ConstitutionEvaluation target)
    {
        // Unknown target evaluation is not evidence of a different effective score.
        // Exact raw preservation is separately mandatory in preparation/frame validation.
        if (source.State == "valid" && !source.IsFallback && source.Score is not null && source.Modifier is not null
            && target.EffectiveState == "determined"
            && (source.RawInput != target.RawInput || source.Score != target.Score || source.Modifier != target.Modifier))
        {
            Reject(source.RawInput != target.RawInput ? "target.constitution-input-changed"
                : "target.constitution-effect-changed", "/Facts/Inputs/constitution");
        }
    }

    internal static Result ValidateCompleted(CharacterMigrationPlanningContext context, FighterMigrationArtifacts artifacts,
        FighterMigrationCalculationContext calculation, FighterMigrationBaseline baseline, ICharacterComposition candidate,
        Func<BuildRules, ICharacterComposition, BuildView>? completedProjection = null)
    {
        var acceptance = EditAcceptanceCandidate.Create(context.OperationId, context.Source.Revision);
        var intent = calculation.Intent;
        var evaluated = calculation.Evaluation;
        var frame = InitialHpInputFrameV1.Encode(context, intent);
        var hash = InitialHpInputFrameV1.Hash(frame);
        var ruleset = new Ruleset();
        var decoded = ruleset.DeserializePersistedComposition(JsonSerializer.Serialize(candidate, candidate.GetType()));
        var facts = BuildRules.Facts(decoded);
        var rules = new BuildRules(artifacts.Target, FighterMigrationArtifacts.TargetBinding);
        rules.Validate(decoded);
        var completeFrame = InitialHpInputFrameV1.EncodeCompleted(context, intent.OriginalSourceSet, facts);
        if (!frame.SequenceEqual(completeFrame))
        {
            Reject("target.input-binding-mismatch", FirstIntentDifference(frame, completeFrame));
        }
        if (!baseline.HasSameProvenance(facts.Advancement!.MigrationBaseline!))
        {
            Reject("target.input-binding-mismatch", "/Facts/Advancement/MigrationBaseline");
        }
        // Public verified registration always uses the real Ruleset projection.
        // This internal per-instance boundary permits an explicitly test-local
        // completed-projection fault; it cannot replace decoding, bound facts,
        // provenance, comparison or the final contextual validator.
        var view = completedProjection is null ? rules.View(decoded) : completedProjection(rules, decoded);
        var root = view.RetainedAnswers.SingleOrDefault(answer =>
            answer.DecisionId == intent.Entry.GrantOccurrence && answer.AnswerId == intent.Entry.ClassElementId);
        if (root is null || (calculation.Root.Active ? root.State != AnswerState.Active
                : root.State != AnswerState.Invalid || root.Reasons.Count == 0
                    || root.Reasons.Any(reason => reason.Code != "candidate.source-excluded")))
        {
            Reject("target.root-context-mismatch", "/Facts/Advancement/Entries/0/Active");
        }
        var provider = Provider(artifacts);
        var completeEvaluation = ConstitutionEvaluation.FromView(calculation.Root,
            BuildEvaluationIntent.FromCompositionFacts(facts, facts.SourceIds!), view, provider.UnresolvedConstitutionDependencies(facts));
        if (!evaluated.SameEvaluation(completeEvaluation))
        {
            Reject("target.constitution-evaluation-mismatch", "/Facts/Inputs/constitution");
        }
        provider.ValidatePersistedComposition(decoded, CharacterCompositionValidationContext.Tentative(
            context.Source.CharacterId, context.Source.OwnerId, "DND5E5", FighterMigrationArtifacts.TargetBinding,
            FighterMigrationBaseline.TargetPackDigest, acceptance, migrationCandidate: true));
        return new(decoded, view, calculation, baseline, hash);
    }

    internal static CharacterAdvancementCapabilityProvider Provider(FighterMigrationArtifacts artifacts)
    {
        var target = FighterMigrationArtifacts.TargetBinding;
        return new(new("DND5E5", target.PackId, target.PackVersion, target.CharacterElementId, "character-advancement", 1),
            FighterMigrationBaseline.TargetPackDigest,
            artifacts.Target.Elements[FighterMigrationArtifacts.Fighter].Property<FighterAdvancementProperty>()!, artifacts.Target);
    }

    private static void Reject(string reason, string pointer)
    {
        throw new FighterMigrationPlanRejectedException(new("target-representation-unresolved", reason, "Target.Composition#" + pointer));
    }

    private static string FirstIntentDifference(byte[] expected, byte[] actual)
    {
        using var left = JsonDocument.Parse(expected);
        using var right = JsonDocument.Parse(actual);
        var pointer = Difference(left.RootElement.GetProperty("Intent"), right.RootElement.GetProperty("Intent"), "");
        if (pointer.StartsWith("/Entries", StringComparison.Ordinal) || pointer.StartsWith("/ClassChoices", StringComparison.Ordinal))
        {
            return "/Facts/Advancement" + pointer;
        }
        return "/Facts" + (pointer.StartsWith("/SelectedSourceIds", StringComparison.Ordinal)
            ? pointer.Replace("/SelectedSourceIds", "/SourceIds", StringComparison.Ordinal) : pointer);
    }

    private static string Difference(JsonElement left, JsonElement right, string path)
    {
        if (left.ValueKind != right.ValueKind)
        {
            return path;
        }
        if (left.ValueKind == JsonValueKind.Object)
        {
            var leftMembers = left.EnumerateObject().ToArray();
            var rightMembers = right.EnumerateObject().ToDictionary(property => property.Name, property => property.Value, StringComparer.Ordinal);
            foreach (var member in leftMembers)
            {
                var memberPath = path + "/" + FighterMigrationPath.Token(member.Name);
                if (!rightMembers.Remove(member.Name, out var value))
                {
                    return memberPath;
                }
                if (!JsonElement.DeepEquals(member.Value, value))
                {
                    return Difference(member.Value, value, memberPath);
                }
            }
            return rightMembers.Count == 0 ? path : path + "/" + FighterMigrationPath.Token(rightMembers.Keys.Order(StringComparer.Ordinal).First());
        }
        if (left.ValueKind == JsonValueKind.Array)
        {
            var leftItems = left.EnumerateArray().ToArray();
            var rightItems = right.EnumerateArray().ToArray();
            for (var index = 0; index < Math.Min(leftItems.Length, rightItems.Length); index++)
            {
                if (!JsonElement.DeepEquals(leftItems[index], rightItems[index]))
                {
                    return Difference(leftItems[index], rightItems[index], path + "/" + index);
                }
            }
        }
        return path;
    }
}

using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Migration;

namespace Starlights.RuleSets.DND5E5.Building.Migration;

internal static class FighterMigrationPreviewBuilder
{
    internal const string Kind = "dnd5e5.us04.fighter-migration";
    internal sealed record Issue(CharacterMigrationIssue Value, string Reason, string Kind,
        int? ReasonIssueIndex = null, DiagnosticSubject? Subject = null);

    internal static IReadOnlyList<Issue> Blocking(FighterMigrationDiagnostic diagnostic)
    {
        var kind = diagnostic.Category == "target-representation-unresolved" ? "representation" : "classification";
        return [new(diagnostic.Issues[0], diagnostic.Reason, kind, 1), new(diagnostic.Issues[1], diagnostic.Reason, kind)];
    }

    internal static IReadOnlyList<Issue> Native(FighterMigrationCandidateBuilder.Result candidate)
    {
        var facts = BuildRules.Facts(candidate.Composition);
        var result = new List<Issue>();
        void Add(EligibilityReason reason, string kind)
        {
            if (reason.Code == "weapon.reference-unresolved")
            {
                throw new FighterMigrationPlanRejectedException(new("target-representation-unresolved",
                    "target.weapon-reference-unresolved", "Target.Composition#/Facts/WeaponId"));
            }
            var path = reason.Code switch
            {
                "migration.hp-pending" => "Target.Composition#/Facts/Advancement/MigrationBaseline",
                "constitution-input-absent" => "Target.Composition#/Facts/Inputs/constitution",
                "fighter-context-unavailable" => "Target.Composition#/Facts/Advancement/Entries/0/Active",
                _ => Path(reason.Subject, facts)
            };
            if (!FighterMigrationIssueCatalog.Messages.ContainsKey(reason.Code))
            {
                throw new FighterMigrationPlanRejectedException(new("target-representation-unresolved",
                    "target.diagnostic-code-unsupported", path));
            }
            result.Add(new(new(reason.Code, path, false), reason.Code, kind, Subject: reason.Subject));
        }
        foreach (var issue in candidate.View.CompletionIssues)
        {
            Add(issue, "completion");
        }
        foreach (var issue in candidate.View.ReadinessIssues)
        {
            Add(issue, issue.Code == "migration.hp-pending" ? "hp" : "readiness");
        }
        foreach (var reason in candidate.Baseline.PendingReasonsAtApproval)
        {
            var (code, subject) = reason switch
            {
                FighterMigrationPendingReason.ConstitutionInputAbsent =>
                    ("constitution-input-absent", new DiagnosticSubject("ability-input", "constitution", null)),
                FighterMigrationPendingReason.FighterContextUnavailable =>
                    ("fighter-context-unavailable", new DiagnosticSubject("entry", candidate.Baseline.EntryId.ToString("D"), null)),
                FighterMigrationPendingReason.EffectiveConstitutionUndetermined =>
                    ("effective-constitution-undetermined", new DiagnosticSubject("statistic", "constitution", null)),
                _ => throw new InvalidOperationException("Unknown pending reason.")
            };
            Add(new(code, FighterMigrationIssueCatalog.Messages[code], subject, []), "hp");
        }
        foreach (var answer in candidate.View.RetainedAnswers)
        {
            foreach (var reason in answer.Reasons)
            {
                Add(reason, "completion");
            }
        }
        return result.DistinctBy(issue => issue.Value).OrderBy(issue => issue.Value.Path, StringComparer.Ordinal)
            .ThenBy(issue => issue.Value.Code, StringComparer.Ordinal).ToArray();
    }

    internal static CharacterMigrationPreviewInfo Create(string disposition, string validation,
        IReadOnlyList<Issue> issues, FighterMigrationCandidateBuilder.Result? candidate = null)
    {
        var summaries = issues.Select((issue, index) => Summary(issue, index)).ToArray();
        var detail = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Source"] = Tuple(FighterMigrationArtifacts.SourceBinding, FighterMigrationBaseline.SourcePackDigest),
            ["Target"] = Tuple(FighterMigrationArtifacts.TargetBinding, FighterMigrationBaseline.TargetPackDigest),
            ["PolicyVersion"] = FighterMigrationArtifacts.Pair.PolicyVersion, ["SchemaVersion"] = 1,
            ["Disposition"] = disposition, ["TargetValidation"] = validation,
            ["IssueCodes"] = issues.Select(issue => issue.Value.Code).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
            ["IssueSummaries"] = summaries
        };
        if (candidate is not null)
        {
            var evaluated = candidate.Calculation.Evaluation;
            var mastery = candidate.Calculation.Intent.ClassChoices.SingleOrDefault();
            var hp = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Method"] = "starting-migration-baseline",
                ["RuleInput"] = new { Kind = "rule-constant", Value = 10, Origin = "ruleset" },
                ["State"] = candidate.Baseline.Status == FighterMigrationBaselineStatus.Pending ? "pending" : "resolved",
                ["InputState"] = evaluated.InputState,
                ["Reasons"] = candidate.Baseline.PendingReasonsAtApproval.Select(reason => reason switch
                {
                    FighterMigrationPendingReason.ConstitutionInputAbsent => "constitution-input-absent",
                    FighterMigrationPendingReason.FighterContextUnavailable => "fighter-context-unavailable",
                    FighterMigrationPendingReason.EffectiveConstitutionUndetermined => "effective-constitution-undetermined",
                    _ => throw new InvalidOperationException("Unknown pending reason.")
                }).ToArray()
            };
            if (candidate.Baseline.Resolution is { } resolution)
            {
                hp["Evaluation"] = new { Input = resolution.ConstitutionInput, Score = resolution.EffectiveConstitutionScore,
                    Modifier = resolution.EffectiveConstitutionModifier, Base = resolution.BaselineBase, CurrentAdjustment = 0 };
            }
            var migration = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["EntryId"] = candidate.Baseline.EntryId.ToString("D"), ["BaselineId"] = candidate.Baseline.BaselineId.ToString("D"),
                ["TentativeTargetRevision"] = candidate.Baseline.Approval.CommittedTargetRevision,
                ["RootState"] = evaluated.RootActive ? "active" : "source-excluded", ["RetainedClassLevel"] = 1,
                ["Mastery"] = new { State = mastery is null ? "absent" : mastery.Answers.Count == 0 ? "present-empty" : "present-ordered",
                    Count = mastery?.Answers.Count ?? 0 }, ["HP"] = hp
            };
            if (evaluated.RootActive)
            {
                migration["ActiveCharacterLevel"] = 1;
            }
            detail["Migration"] = migration;
            var allocated = BuildRules.Facts(candidate.Composition).WeaponId is not null;
            detail["CandidateReadiness"] = new { candidate.View.BuildComplete, candidate.View.SheetReady,
                WeaponAssignment = !allocated ? "not-allocated" : candidate.View.ReadinessIssues.Any(issue => issue.Code == "weapon.wield-intent-required")
                    ? "required" : "assigned" };
        }
        var preview = new CharacterMigrationPreviewInfo(disposition, validation, Kind, 1, JsonSerializer.SerializeToElement(detail));
        ValidateProjection(preview, issues, candidate);
        return preview;
    }

    // The independent schema validator deliberately has no source/Issues/candidate
    // authority. This second, internal check binds every summary and native subject
    // to the actual validated candidate and owner-facing issue at the same index.
    internal static void ValidateProjection(CharacterMigrationPreviewInfo preview,
        IReadOnlyList<Issue> issues, FighterMigrationCandidateBuilder.Result? candidate)
    {
        var allowed = new FighterMigrationPreviewDetailValidator().IsAllowed(preview);
        if (allowed)
        {
            var summaries = preview.Detail.GetProperty("IssueSummaries").EnumerateArray().ToArray();
            allowed = summaries.Length == issues.Count && summaries.Select((summary, index) =>
                JsonElement.DeepEquals(summary, JsonSerializer.SerializeToElement(Summary(issues[index], index)))).All(value => value);
        }
        if (allowed && candidate is not null)
        {
            var readiness = preview.Detail.GetProperty("CandidateReadiness");
            var allocated = BuildRules.Facts(candidate.Composition).WeaponId is not null;
            var weapon = !allocated ? "not-allocated"
                : candidate.View.ReadinessIssues.Any(issue => issue.Code == "weapon.wield-intent-required") ? "required" : "assigned";
            var migration = preview.Detail.GetProperty("Migration");
            var mastery = candidate.Calculation.Intent.ClassChoices.SingleOrDefault();
            var masteryState = mastery is null ? "absent" : mastery.Answers.Count == 0 ? "present-empty" : "present-ordered";
            var hp = migration.GetProperty("HP");
            allowed = Native(candidate).SequenceEqual(issues)
                && readiness.GetProperty("BuildComplete").GetBoolean() == candidate.View.BuildComplete
                && readiness.GetProperty("SheetReady").GetBoolean() == candidate.View.SheetReady
                && readiness.GetProperty("WeaponAssignment").GetString() == weapon
                && migration.GetProperty("EntryId").GetString() == candidate.Baseline.EntryId.ToString("D")
                && migration.GetProperty("BaselineId").GetString() == candidate.Baseline.BaselineId.ToString("D")
                && migration.GetProperty("TentativeTargetRevision").GetInt64() == candidate.Baseline.Approval.CommittedTargetRevision
                && migration.GetProperty("RootState").GetString() == (candidate.Calculation.Evaluation.RootActive ? "active" : "source-excluded")
                && migration.GetProperty("Mastery").GetProperty("State").GetString() == masteryState
                && migration.GetProperty("Mastery").GetProperty("Count").GetInt32() == (mastery?.Answers.Count ?? 0)
                && hp.GetProperty("State").GetString() == (candidate.Baseline.Resolution is null ? "pending" : "resolved")
                && hp.GetProperty("InputState").GetString() == candidate.Calculation.Evaluation.InputState;
            if (allowed && candidate.Baseline.Resolution is { } resolution)
            {
                allowed = JsonElement.DeepEquals(hp.GetProperty("Evaluation"), JsonSerializer.SerializeToElement(new
                {
                    Input = resolution.ConstitutionInput, Score = resolution.EffectiveConstitutionScore,
                    Modifier = resolution.EffectiveConstitutionModifier, Base = resolution.BaselineBase, CurrentAdjustment = 0
                }));
            }
        }
        if (allowed && candidate is null)
        {
            allowed = issues.Count == 2 && issues[0].Value.Blocking && issues[1].Value.Blocking
                && issues[0].Value.Path == issues[1].Value.Path && issues[0].Reason == issues[1].Value.Code;
        }
        if (!allowed)
        {
            throw new FighterMigrationPlanRejectedException(new("target-representation-unresolved",
                "target.diagnostic-code-unsupported", "Target.View#"));
        }
    }

    private static object Tuple(CharacterContentBinding binding, string digest)
    {
        return new { RulesetId = "DND5E5", binding.PackId, binding.PackVersion, binding.CharacterElementId, RawPackSha256 = digest };
    }

    private static Dictionary<string, object?> Summary(Issue issue, int index)
    {
        var summary = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["IssueIndex"] = index, ["Code"] = issue.Value.Code, ["ReasonCode"] = issue.Reason,
            ["Message"] = FighterMigrationIssueCatalog.Messages[issue.Reason], ["Blocking"] = issue.Value.Blocking, ["Kind"] = issue.Kind
        };
        if (issue.ReasonIssueIndex is { } reason)
        {
            summary["ReasonIssueIndex"] = reason;
        }
        if (issue.Subject is { } subject)
        {
            summary["Subject"] = new { subject.Kind, subject.Id };
        }
        return summary;
    }

    private static string Path(DiagnosticSubject subject, BuildFacts facts)
    {
        var token = FighterMigrationPath.Token(subject.Id);
        if (subject.Kind == "ability-input")
        {
            return "Target.Composition#/Facts/Inputs/" + token;
        }
        if (subject.Kind == "selection")
        {
            if (facts.Choices.ContainsKey(subject.Id))
            {
                return "Target.Composition#/Facts/Choices/" + token;
            }
            for (var index = 0; index < facts.Advancement!.ClassChoices.Count; index++)
            {
                var choice = facts.Advancement.ClassChoices[index];
                if (FighterChoiceIdentity.Selection(Guid.Parse(choice.EntryId), choice.GrantPath, choice.DecisionId) == subject.Id)
                {
                    return "Target.Composition#/Facts/Advancement/ClassChoices/" + index;
                }
            }
            return FighterChoiceIdentity.TryReadSelection(subject.Id, out _)
                ? "Target.Composition#/Facts/Advancement/ClassChoices"
                : "Target.Composition#/Facts/Choices/" + token;
        }
        if (subject.Kind == "owned-item")
        {
            for (var receiptIndex = 0; receiptIndex < facts.Receipts.Count; receiptIndex++)
            {
                var receipt = facts.Receipts[receiptIndex];
                for (var itemIndex = 0; itemIndex < receipt.Items.Count; itemIndex++)
                {
                    if (receipt.Items[itemIndex].Id == subject.Id)
                    {
                        return $"Target.Composition#/Facts/Receipts/{receiptIndex}/Items/{itemIndex}";
                    }
                }
            }
        }
        if (subject.Kind == "source")
        {
            return "Target.Composition#/Facts/SourceIds";
        }
        return "Target.View#/" + (subject.Kind == "statistic" ? "Statistics/" + token
            : "Occurrences/" + FighterMigrationPath.Token(subject.OriginId ?? subject.Id));
    }
}

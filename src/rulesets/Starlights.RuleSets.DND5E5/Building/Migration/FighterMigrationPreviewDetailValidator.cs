using System.Text;
using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Migration;

namespace Starlights.RuleSets.DND5E5.Building.Migration;

// Independently registered finite schema validator. No candidate, trust flag, mutable
// artifact, owner state, or external side effect participates in schema validation.
internal sealed class FighterMigrationPreviewDetailValidator : ICharacterMigrationPreviewDetailValidator
{
    private static readonly UTF8Encoding _utf8 = new(false, true);
    private static readonly string[] _categories = ["source-classification-unresolved", "target-representation-unresolved",
        "source-validation-invalid", "source-not-applicable", "source-artifact-untrusted", "target-artifact-untrusted"];

    public CharacterMigrationPair Pair => FighterMigrationArtifacts.Pair;

    public bool IsAllowed(CharacterMigrationPreviewInfo preview)
    {
        try
        {
            if (preview.DetailKind != FighterMigrationPreviewBuilder.Kind || preview.DetailVersion != 1
                || preview.Detail.ValueKind != JsonValueKind.Object || preview.Detail.GetRawText().Length > 65536)
            {
                return false;
            }
            var root = Object(preview.Detail, ["Source", "Target", "PolicyVersion", "SchemaVersion", "Disposition",
                "TargetValidation", "IssueCodes", "IssueSummaries"], ["Migration", "CandidateReadiness"]);
            Tuple(root["Source"], FighterMigrationArtifacts.SourceBinding, FighterMigrationBaseline.SourcePackDigest);
            Tuple(root["Target"], FighterMigrationArtifacts.TargetBinding, FighterMigrationBaseline.TargetPackDigest);
            Require(Text(root["PolicyVersion"]) == Pair.PolicyVersion && Integer(root["SchemaVersion"]) == 1);
            var disposition = Text(root["Disposition"], "applicable", "not-applicable", "invalid", "unresolved");
            var validation = Text(root["TargetValidation"], "valid", "invalid", "unresolved", "not-evaluated");
            Require(disposition == preview.SourceClassification && validation == preview.TargetValidation
                && (disposition == "applicable" || validation != "valid"));
            var codes = Strings(root["IssueCodes"]);
            Require(codes.All(FighterMigrationIssueCatalog.Messages.ContainsKey)
                && codes.SequenceEqual(codes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal), StringComparer.Ordinal));
            var summaries = Array(root["IssueSummaries"]);
            var summaryCodes = new List<string>();
            var blocking = false;
            for (var index = 0; index < summaries.Length; index++)
            {
                var summary = Object(summaries[index], ["IssueIndex", "Code", "ReasonCode", "Message", "Blocking", "Kind"],
                    ["ReasonIssueIndex", "Subject"]);
                Require(Integer(summary["IssueIndex"]) == index);
                var code = Text(summary["Code"]);
                var reason = Text(summary["ReasonCode"]);
                Require(FighterMigrationIssueCatalog.Messages.ContainsKey(code)
                    && FighterMigrationIssueCatalog.Messages.TryGetValue(reason, out var message) && Text(summary["Message"]) == message);
                summaryCodes.Add(code);
                var isBlocking = Boolean(summary["Blocking"]);
                blocking |= isBlocking;
                var kind = Text(summary["Kind"], "classification", "representation", "completion", "readiness", "hp");
                Require(isBlocking ? kind is "classification" or "representation" : kind is "completion" or "readiness" or "hp");
                if (_categories.Contains(code, StringComparer.Ordinal))
                {
                    Require(isBlocking && code != reason && summary.TryGetValue("ReasonIssueIndex", out var companion)
                        && Integer(companion) == index + 1 && index + 1 < summaries.Length);
                    var next = Object(summaries[index + 1], ["IssueIndex", "Code", "ReasonCode", "Message", "Blocking", "Kind"],
                        ["ReasonIssueIndex", "Subject"]);
                    Require(Text(next["Code"]) == reason && Text(next["ReasonCode"]) == reason
                        && Boolean(next["Blocking"]) && Text(next["Kind"]) == kind);
                    Require(code switch
                    {
                        "source-not-applicable" => reason == "source.fighter-root-absent",
                        "source-artifact-untrusted" => reason == "artifact.source-digest-mismatch",
                        "target-artifact-untrusted" => reason == "artifact.target-digest-mismatch",
                        "target-representation-unresolved" => reason.StartsWith("target.", StringComparison.Ordinal),
                        _ => reason.StartsWith("source.", StringComparison.Ordinal)
                    });
                }
                else
                {
                    Require(code == reason && !summary.ContainsKey("ReasonIssueIndex"));
                    Require(isBlocking
                        ? index > 0 && _categories.Contains(Text(summaries[index - 1].GetProperty("Code")), StringComparer.Ordinal)
                            && Text(summaries[index - 1].GetProperty("ReasonCode")) == code
                        : !code.StartsWith("source.", StringComparison.Ordinal) && !code.StartsWith("target.", StringComparison.Ordinal)
                            && !code.StartsWith("artifact.", StringComparison.Ordinal));
                }
                if (summary.TryGetValue("Subject", out var subject))
                {
                    Require(!isBlocking);
                    var fields = Object(subject, ["Kind", "Id"]);
                    Text(fields["Kind"], "selection", "ability-input", "owned-item", "source", "element", "statistic", "occurrence", "entry");
                    Require(Text(fields["Id"]).Length <= 4096);
                }
            }
            Require(codes.SequenceEqual(summaryCodes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal), StringComparer.Ordinal));
            var applicable = disposition == "applicable" && validation == "valid";
            Require(root.ContainsKey("Migration") == applicable && root.ContainsKey("CandidateReadiness") == applicable
                && (applicable ? !blocking : blocking));
            if (!applicable)
            {
                return true;
            }
            var migration = Object(root["Migration"], ["EntryId", "BaselineId", "TentativeTargetRevision", "RootState",
                "RetainedClassLevel", "Mastery", "HP"], ["ActiveCharacterLevel"]);
            var entry = Uuid(migration["EntryId"]);
            var baseline = Uuid(migration["BaselineId"]);
            Require(entry != baseline && Integer(migration["TentativeTargetRevision"]) >= 1
                && Integer(migration["RetainedClassLevel"]) == 1);
            var active = Text(migration["RootState"], "active", "source-excluded") == "active";
            Require(migration.ContainsKey("ActiveCharacterLevel") == active);
            if (active)
            {
                Require(Integer(migration["ActiveCharacterLevel"]) == 1);
            }
            var mastery = Object(migration["Mastery"], ["State", "Count"]);
            var state = Text(mastery["State"], "absent", "present-empty", "present-ordered");
            var count = Integer(mastery["Count"]);
            Require(state == "present-ordered" ? count is >= 1 and <= 3 : count == 0);
            var hp = Object(migration["HP"], ["Method", "RuleInput", "State", "InputState", "Reasons"], ["Evaluation"]);
            Require(Text(hp["Method"]) == "starting-migration-baseline");
            var rule = Object(hp["RuleInput"], ["Kind", "Value", "Origin"]);
            Require(Text(rule["Kind"]) == "rule-constant" && Integer(rule["Value"]) == 10 && Text(rule["Origin"]) == "ruleset");
            var resolved = Text(hp["State"], "pending", "resolved") == "resolved";
            var input = Text(hp["InputState"], "absent", "valid", "invalid", "indeterminate");
            var reasons = Strings(hp["Reasons"]);
            string[] order = ["constitution-input-absent", "fighter-context-unavailable", "effective-constitution-undetermined"];
            Require(reasons.All(reason => order.Contains(reason, StringComparer.Ordinal))
                && reasons.SequenceEqual(order.Where(reason => reasons.Contains(reason, StringComparer.Ordinal)), StringComparer.Ordinal));
            Require(hp.ContainsKey("Evaluation") == resolved
                && (input == "absent") == reasons.Contains(order[0], StringComparer.Ordinal)
                && !active == reasons.Contains(order[1], StringComparer.Ordinal));
            if (resolved)
            {
                Require(active && input == "valid" && reasons.Length == 0);
                var evaluation = Object(hp["Evaluation"], ["Input", "Score", "Modifier", "Base", "CurrentAdjustment"]);
                var score = Integer(evaluation["Score"]);
                var modifier = Integer(evaluation["Modifier"]);
                Require(Integer(evaluation["Input"]) is >= 3 and <= 18 && score is >= 3 and <= 30
                    && modifier is >= -5 and <= 10 && modifier == (long)Math.Floor((score - 10) / 2.0)
                    && Integer(evaluation["Base"]) == 10 + modifier && Integer(evaluation["CurrentAdjustment"]) == 0);
            }
            else
            {
                Require(reasons.Length > 0 && (input is not ("invalid" or "indeterminate") || reasons.Contains(order[2], StringComparer.Ordinal))
                    && (!active || input != "valid" || reasons.Contains(order[2], StringComparer.Ordinal)));
            }
            var readiness = Object(root["CandidateReadiness"], ["BuildComplete", "SheetReady", "WeaponAssignment"]);
            Boolean(readiness["BuildComplete"]);
            var ready = Boolean(readiness["SheetReady"]);
            var weapon = Text(readiness["WeaponAssignment"], "not-allocated", "assigned", "required");
            Require((resolved || !ready) && (weapon != "required" || !ready)
                && (!ready || !summaries.Any(summary => Text(summary.GetProperty("Kind")) is "readiness" or "hp"))
                && (weapon == "required") == codes.Contains("weapon.wield-intent-required", StringComparer.Ordinal)
                && (!resolved) == codes.Contains("migration.hp-pending", StringComparer.Ordinal)
                && order.All(reason => reasons.Contains(reason, StringComparer.Ordinal) == codes.Contains(reason, StringComparer.Ordinal)));
            return true;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            return false;
        }
    }

    private static void Tuple(JsonElement element, CharacterContentBinding binding, string digest)
    {
        var fields = Object(element, ["RulesetId", "PackId", "PackVersion", "CharacterElementId", "RawPackSha256"]);
        Require(Text(fields["RulesetId"]) == "DND5E5" && Text(fields["PackId"]) == binding.PackId
            && Text(fields["PackVersion"]) == binding.PackVersion && Text(fields["CharacterElementId"]) == binding.CharacterElementId
            && Text(fields["RawPackSha256"]) == digest);
    }

    private static Dictionary<string, JsonElement> Object(JsonElement element, IReadOnlyList<string> required,
        IReadOnlyList<string>? optional = null)
    {
        Require(element.ValueKind == JsonValueKind.Object);
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            Require((required.Contains(property.Name, StringComparer.Ordinal) || optional?.Contains(property.Name, StringComparer.Ordinal) == true)
                && result.TryAdd(property.Name, property.Value));
        }
        Require(required.All(result.ContainsKey));
        return result;
    }

    private static string Text(JsonElement element, params string[] allowed)
    {
        Require(element.ValueKind == JsonValueKind.String);
        var value = element.GetString()!;
        Require(!string.IsNullOrWhiteSpace(value) && (allowed.Length == 0 || allowed.Contains(value, StringComparer.Ordinal)));
        _utf8.GetByteCount(value);
        return value;
    }

    private static long Integer(JsonElement element)
    {
        Require(element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out _));
        return element.GetInt64();
    }

    private static bool Boolean(JsonElement element)
    {
        Require(element.ValueKind is JsonValueKind.True or JsonValueKind.False);
        return element.GetBoolean();
    }

    private static JsonElement[] Array(JsonElement element)
    {
        Require(element.ValueKind == JsonValueKind.Array);
        return element.EnumerateArray().ToArray();
    }

    private static string[] Strings(JsonElement element)
    {
        return Array(element).Select(value => Text(value)).ToArray();
    }

    private static Guid Uuid(JsonElement element)
    {
        var value = Text(element);
        Require(Guid.TryParseExact(value, "D", out var id) && id.ToString("D") == value
            && value[14] == '5' && value[19] is '8' or '9' or 'a' or 'b');
        return id;
    }

    private static void Require(bool condition)
    {
        if (!condition)
        {
            throw new JsonException("The Fighter preview does not match its finite detail schema.");
        }
    }
}

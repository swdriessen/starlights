using System.Text.Json;
using Starlights.RuleSets.Core.Progression;

namespace Starlights.RuleSets.Core.Content.Rules.Selection;

/// <summary>A Selection count determined by the nearest named progression.</summary>
public sealed class ProgressionSelectionCount
{
    private ProgressionSelectionCount(string progression, IReadOnlyList<Threshold> thresholds)
    {
        Progression = progression;
        Thresholds = thresholds;
    }

    /// <summary>A lower level boundary and its required number of answers.</summary>
    public sealed record Threshold(int AtLeast, int Count);

    /// <summary>The named progression to resolve from the decision owner.</summary>
    public string Progression { get; }

    /// <summary>The strictly ordered, positive thresholds.</summary>
    public IReadOnlyList<Threshold> Thresholds { get; }

    internal static ProgressionSelectionCount Read(JsonElement value)
    {
        if (!HasFields(value, "subject", "progression", "thresholds")
            || !value.TryGetProperty("subject", out var subject) || subject.ValueKind != JsonValueKind.String
            || subject.GetString() != "current-or-nearest"
            || !value.TryGetProperty("progression", out var progression) || progression.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(progression.GetString())
            || !value.TryGetProperty("thresholds", out var thresholds) || thresholds.ValueKind != JsonValueKind.Array)
        {
            throw RuleDeclaration.Invalid();
        }

        var parsed = new List<Threshold>();
        foreach (var item in thresholds.EnumerateArray())
        {
            if (!HasFields(item, "atLeast", "count")
                || !item.TryGetProperty("atLeast", out var level) || level.ValueKind != JsonValueKind.Number
                || !level.TryGetInt32(out var atLeast)
                || !item.TryGetProperty("count", out var count) || count.ValueKind != JsonValueKind.Number
                || !count.TryGetInt32(out var amount)
                || atLeast <= 0 || amount <= 0 || parsed.Count > 0 && atLeast <= parsed[^1].AtLeast)
            {
                throw RuleDeclaration.Invalid();
            }
            parsed.Add(new(atLeast, amount));
        }
        if (parsed.Count == 0)
        {
            throw RuleDeclaration.Invalid();
        }
        return new(progression.GetString()!, Array.AsReadOnly(parsed.ToArray()));
    }

    /// <summary>Resolves against established ancestors, before expanding any answers.</summary>
    public ProgressionSelectionCountResult Resolve(OccurrenceKey owner, IReadOnlySet<OccurrenceKey> occurrences,
        IReadOnlyList<ProgressionBinding> bindings)
    {
        var progression = ProgressionResolver.Resolve(owner, Progression, occurrences, bindings);
        if (progression.State != ProgressionResolutionState.Resolved)
        {
            return new(null, progression.State == ProgressionResolutionState.Invalid
                ? ProgressionSelectionCountReason.InvalidProgression
                : ProgressionSelectionCountReason.MissingProgression);
        }
        var threshold = Thresholds.LastOrDefault(item => item.AtLeast <= progression.Level);
        return threshold is null
            ? new(null, ProgressionSelectionCountReason.NoApplicableThreshold)
            : new(threshold.Count, null);
    }

    private static bool HasFields(JsonElement value, params string[] names)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            return false;
        }
        var fields = value.EnumerateObject().Select(property => property.Name).ToArray();
        return fields.Length == names.Length && fields.Distinct(StringComparer.Ordinal).Count() == fields.Length
            && fields.All(field => names.Contains(field, StringComparer.Ordinal));
    }
}

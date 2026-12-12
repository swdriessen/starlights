namespace Starlights.RuleSets.DND5E5.Building;

// Calculation only: eligibility and owner authority must be established before use.
internal static class NumericFeatAbilityCalculation
{
    internal sealed record Increase(
        int AttainedLevel, string OwnerOrder, string SourceId, string AbilityId, int Amount, int Maximum);

    internal sealed record Result(int? Score, IReadOnlyList<FeatAbilityContribution> Contributions);

    internal static Result Calculate(string abilityId, int? baseline, IReadOnlyList<Increase> increases)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(abilityId);
        ArgumentNullException.ThrowIfNull(increases);
        if (increases.Any(increase => increase is null || increase.AttainedLevel < 0
                || string.IsNullOrWhiteSpace(increase.OwnerOrder) || string.IsNullOrWhiteSpace(increase.SourceId)
                || increase.AbilityId != abilityId || increase.Amount is < 1 or > 2
                || increase.Maximum is not (20 or 30))
            || increases.Select(increase => increase.SourceId).Distinct(StringComparer.Ordinal).Count() != increases.Count
            || increases.Select(increase => increase.Maximum).Distinct().Count() > 1)
        {
            throw new ArgumentException("Numeric feat contributions are invalid or use mixed maximums.", nameof(increases));
        }

        var score = baseline;
        var contributions = new List<FeatAbilityContribution>(increases.Count);
        foreach (var increase in increases.OrderBy(item => item.AttainedLevel)
                     .ThenBy(item => item.OwnerOrder, StringComparer.Ordinal))
        {
            int? applied = score is null ? null
                : (int)Math.Min(increase.Amount, Math.Max(0L, (long)increase.Maximum - score.Value));
            score = applied is null ? null : checked(score!.Value + applied.Value);
            contributions.Add(new(increase.SourceId, abilityId, increase.Amount, applied,
                applied is null ? null : increase.Amount - applied.Value));
        }

        return new(score, contributions.AsReadOnly());
    }
}

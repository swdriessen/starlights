namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Calculates already-qualified ability increases against their individual limits.
/// </summary>
internal static class FeatAbilityIncreaseCalculator
{
    /// <summary>
    /// Applies independently qualified contributions in class-level order. Missing baselines
    /// remain unresolved; this method does not qualify choices or infer their declarations.
    /// </summary>
    internal static Result Calculate(
        IReadOnlyDictionary<string, int?> baseline,
        IReadOnlyList<Increase> increases)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(increases);
        if (increases.Any(increase => increase is null
                || increase.ClassLevel is < 1 or > 20
                || string.IsNullOrWhiteSpace(increase.SourceOccurrenceId)
                || increase.Maximum is not (20 or 30)
                || increase.Abilities is null
                || increase.Abilities.Count is < 1 or > 2
                || increase.Abilities.Any(ability => ability is null
                    || string.IsNullOrWhiteSpace(ability.AbilityElementId)
                    || ability.Amount is < 1 or > 2)
                || increase.Abilities.Select(ability => ability.AbilityElementId)
                    .Distinct(StringComparer.Ordinal).Count() != increase.Abilities.Count
                || (increase.Abilities.Count == 2 && increase.Abilities.Any(ability => ability.Amount != 1))
                || (increase.Maximum == 30
                    && (increase.Abilities.Count != 1 || increase.Abilities[0].Amount != 1)))
            || increases.Select(increase => increase.ClassLevel).Distinct().Count() != increases.Count
            || increases.Select(increase => increase.SourceOccurrenceId)
                .Distinct(StringComparer.Ordinal).Count() != increases.Count)
        {
            throw new ArgumentException("Feat increases must have unique ordered sources and valid numeric shapes.", nameof(increases));
        }

        var scores = new Dictionary<string, int?>(baseline, StringComparer.Ordinal);
        var contributions = new List<Contribution>();
        foreach (var increase in increases.OrderBy(increase => increase.ClassLevel))
        {
            foreach (var ability in increase.Abilities)
            {
                var previous = scores.GetValueOrDefault(ability.AbilityElementId);
                int? applied = previous is null
                    ? null
                    : (int)Math.Min(ability.Amount, Math.Max(0L, (long)increase.Maximum - previous.Value));
                scores[ability.AbilityElementId] = applied is null ? null : checked(previous!.Value + applied.Value);
                contributions.Add(new Contribution(
                    increase.SourceOccurrenceId, ability.AbilityElementId, ability.Amount,
                    applied, applied is null ? null : ability.Amount - applied.Value, increase.Maximum));
            }
        }

        return new Result(
            new System.Collections.ObjectModel.ReadOnlyDictionary<string, int?>(scores),
            Array.AsReadOnly(contributions.ToArray()));
    }

    internal sealed record Increase(
        int ClassLevel,
        string SourceOccurrenceId,
        int Maximum,
        IReadOnlyList<AbilityIncrease> Abilities);

    internal sealed record AbilityIncrease(string AbilityElementId, int Amount);

    internal sealed record Contribution(
        string SourceOccurrenceId,
        string AbilityElementId,
        int Requested,
        int? Applied,
        int? Suppressed,
        int Maximum);

    internal sealed record Result(
        IReadOnlyDictionary<string, int?> Scores,
        IReadOnlyList<Contribution> Contributions);
}

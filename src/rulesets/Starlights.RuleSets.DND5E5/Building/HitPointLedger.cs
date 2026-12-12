namespace Starlights.RuleSets.DND5E5.Building;

// Arithmetic only: the caller validates retained facts or a real progression binding.
internal static class HitPointLedger
{
    internal sealed record Gain(string EntryId, int AttainedLevel, bool Active, int? AcceptedBase, int? ModifierAtGain);

    internal static HitPointMechanicResult Evaluate(IReadOnlyList<Gain> inputs, int? modifier,
        bool hasActiveEntry)
    {
        var gains = inputs.Select(gain =>
        {
            int? adjustment = gain.Active && gain.AcceptedBase is not null
                && gain.ModifierAtGain is not null && modifier is not null
                    ? checked(modifier.Value - gain.ModifierAtGain.Value) : null;
            return new HitPointGainResult(adjustment,
                adjustment is null ? null : checked(gain.AcceptedBase!.Value + adjustment.Value));
        }).ToArray();
        var resolved = modifier is not null && hasActiveEntry
            && inputs.Select((gain, index) => !gain.Active || gains[index].Contribution is not null).All(value => value);
        int? total = resolved
            ? checked(gains.Where((_, index) => inputs[index].Active).Sum(gain => gain.Contribution!.Value)) : null;
        return new(total, Array.AsReadOnly(gains));
    }
}

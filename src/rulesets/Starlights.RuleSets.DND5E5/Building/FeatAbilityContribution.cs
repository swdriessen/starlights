namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// A current occurrence-qualified numeric feat contribution.
/// </summary>
public sealed record FeatAbilityContribution(
    string SourceOccurrenceId, string AbilityElementId, int Requested, int? Applied, int? Suppressed);

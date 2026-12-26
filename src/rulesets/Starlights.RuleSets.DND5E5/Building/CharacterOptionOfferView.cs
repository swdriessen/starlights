namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Projects an offered Character Option, its default precedence, and its independent origin.
/// </summary>
public sealed record CharacterOptionOfferView(
    string Id,
    string TargetElementId,
    string Name,
    string? Description,
    string SourceId,
    bool? OfferDefault,
    bool? ElementDefault,
    bool? Override,
    bool EffectiveEnabled,
    string DefaultSource,
    string OriginId,
    IReadOnlyList<DecisionSummary> Decisions,
    IReadOnlyList<MechanicSummary> Mechanics);

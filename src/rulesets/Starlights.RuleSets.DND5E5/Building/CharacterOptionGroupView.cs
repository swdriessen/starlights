namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Projects one declared group of offered Character Options.
/// </summary>
public sealed record CharacterOptionGroupView(
    string Id,
    string Name,
    IReadOnlyList<CharacterOptionOfferView> Offers);

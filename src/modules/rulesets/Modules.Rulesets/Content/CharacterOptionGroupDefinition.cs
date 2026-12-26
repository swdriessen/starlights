namespace Starlights.RuleSets.Core.Content;

/// <summary>
/// Defines a display group of explicitly offered Character Options.
/// </summary>
/// <param name="Id">The stable group identifier.</param>
/// <param name="Name">The group display name.</param>
/// <param name="Offers">The offers declared in display order.</param>
public sealed record CharacterOptionGroupDefinition(
    string Id,
    string Name,
    IReadOnlyList<CharacterOptionOfferDefinition> Offers);

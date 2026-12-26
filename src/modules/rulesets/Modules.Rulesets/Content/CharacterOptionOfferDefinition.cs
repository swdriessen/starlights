namespace Starlights.RuleSets.Core.Content;

/// <summary>
/// Defines one explicitly offered Rule Element and its optional default.
/// </summary>
/// <param name="Id">The stable offer identifier.</param>
/// <param name="TargetElementId">The exact target Rule Element identifier.</param>
/// <param name="DefaultEnabled">The optional offer-level enabled default.</param>
public sealed record CharacterOptionOfferDefinition(
    string Id,
    string TargetElementId,
    bool? DefaultEnabled);

using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>One requested numeric increase of a pinned Ability Element.</summary>
public sealed record FighterAbilityIncreaseRequest(
    [property: JsonRequired] string AbilityId,
    [property: JsonRequired] int Amount);

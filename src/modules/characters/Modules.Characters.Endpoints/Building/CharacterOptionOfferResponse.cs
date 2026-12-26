using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>An offered option, its default precedence and independently granted origin.</summary>
public sealed record CharacterOptionOfferResponse(
    [property: JsonRequired] string Id,
    [property: JsonRequired] string TargetElementId,
    [property: JsonRequired] string Name,
    [property: JsonRequired] string? Description,
    [property: JsonRequired] string SourceId,
    [property: JsonRequired] bool? OfferDefault,
    [property: JsonRequired] bool? ElementDefault,
    [property: JsonRequired] bool? Override,
    [property: JsonRequired] bool EffectiveEnabled,
    [property: JsonRequired] string DefaultSource,
    [property: JsonRequired] string OriginId,
    [property: JsonRequired] IReadOnlyList<CharacterDecisionSummaryResponse> Decisions,
    [property: JsonRequired] IReadOnlyList<CharacterMechanicSummaryResponse> Mechanics);

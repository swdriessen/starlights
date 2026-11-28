using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Associates server-projected decisions, abilities or options with a stage.</summary>
public sealed record CharacterBuildSectionResponse(
    [property: JsonRequired] string Id,
    [property: JsonRequired] string Kind,
    [property: JsonRequired] IReadOnlyList<string> DecisionIds,
    [property: JsonRequired] IReadOnlyList<string> AbilityIds,
    [property: JsonRequired] IReadOnlyList<string> OfferIds);

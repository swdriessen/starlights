using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Eligibility state and the safe reasons supporting that state.</summary>
public sealed record CharacterEligibilityResponse(
    [property: JsonRequired] string State,
    [property: JsonRequired] IReadOnlyList<CharacterReasonResponse> Reasons);

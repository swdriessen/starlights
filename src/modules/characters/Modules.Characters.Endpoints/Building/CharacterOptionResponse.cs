using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>A content-defined candidate; it is not applied until selected.</summary>
public sealed record CharacterOptionResponse(
    [property: JsonRequired] string Id,
    [property: JsonRequired] string Name,
    [property: JsonRequired] string? Description)
{
    /// <summary>Gets the candidate's declared Source identity.</summary>
    [JsonRequired]
    public required string SourceId { get; init; }

    /// <summary>Gets independently evaluated eligibility.</summary>
    [JsonRequired]
    public required CharacterEligibilityResponse Eligibility { get; init; }

    /// <summary>Gets declaration-only decision summaries.</summary>
    [JsonRequired]
    public required IReadOnlyList<CharacterDecisionSummaryResponse> Decisions { get; init; }

    /// <summary>Gets declaration-only mechanic summaries.</summary>
    [JsonRequired]
    public required IReadOnlyList<CharacterMechanicSummaryResponse> Mechanics { get; init; }
}

using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>A recorded input and its resolved effective ability values.</summary>
/// <param name="BaseScore">Resolved input or fallback, distinct from recorded Input and persisted state; available when calculations are unavailable.</param>
public sealed record CharacterAbilityResponse(string Id, string Name, int? Input, [property: JsonRequired] int BaseScore, int? Score, int? Modifier,
    int? OrdinaryScore, int Maximum, bool IsFallback, string? Issue, IReadOnlyList<string> Sources)
{
    /// <summary>Gets calculation reasons; an empty list means no unresolved calculation was reported.</summary>
    [JsonRequired]
    public required IReadOnlyList<CharacterReasonResponse> Issues { get; init; }
}

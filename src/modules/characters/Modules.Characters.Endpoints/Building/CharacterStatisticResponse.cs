using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>A resolved or explicitly unavailable number with inspectable contributing origins.</summary>
public sealed record CharacterStatisticResponse(string Id, string Name, int? Value, IReadOnlyList<string> Sources)
{
    /// <summary>Gets calculation reasons; unresolved values have a nonempty issue list.</summary>
    [JsonRequired]
    public required IReadOnlyList<CharacterReasonResponse> Issues { get; init; }
}

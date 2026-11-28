using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Concrete safe Problem Details contract for owner-visible Character conflicts.</summary>
public sealed record CharacterConflictProblem(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("status"), JsonNumberHandling(JsonNumberHandling.Strict)] int Status,
    [property: JsonPropertyName("detail")] string Detail,
    [property: JsonPropertyName("code")] string Code)
{
    /// <summary>Gets the server correlation identifier when available.</summary>
    [JsonPropertyName("traceId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TraceId { get; init; }
}

using System.Text.Json.Serialization;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>A stable occurrence-qualified Selection and its currently eligible options.</summary>
public sealed record CharacterSelectionResponse(
    [property: JsonRequired] string Id,
    [property: JsonRequired] string Name,
    [property: JsonRequired] int? Count,
    [property: JsonRequired] IReadOnlyList<string> Answers,
    [property: JsonRequired] IReadOnlyList<CharacterOptionResponse> Options)
{
    /// <summary>Gets the owning occurrence path.</summary>
    [JsonRequired]
    public required string OriginId { get; init; }

    /// <summary>Gets the Ruleset-provided stage for this decision.</summary>
    [JsonRequired]
    public required string StageId { get; init; }

    /// <summary>Gets whether at least one answer is required.</summary>
    [JsonRequired]
    public required bool Required { get; init; }

    /// <summary>Gets the number of retained answers.</summary>
    [JsonRequired]
    public required int RecordedCount { get; init; }

    /// <summary>Gets the number of required valid answers remaining.</summary>
    [JsonRequired]
    public required int? RemainingCount { get; init; }

    /// <summary>Gets the number of retained answers beyond the declared count.</summary>
    [JsonRequired]
    public required int? ExcessCount { get; init; }

    /// <summary>Gets the active, invalid or dormant state of each recorded answer.</summary>
    [JsonRequired]
    public required IReadOnlyList<CharacterRecordedAnswerResponse> RecordedAnswers { get; init; }
}

using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>One retained per-level gain and its input provenance.</summary>
public sealed record AuthoredHitPointGain(
    [property: JsonRequired] Guid GainId,
    [property: JsonRequired] Guid EntryId,
    [property: JsonRequired] string GrantId,
    [property: JsonRequired] string ElementId,
    [property: JsonRequired] int AttainedLevel,
    [property: JsonRequired] string Kind,
    [property: JsonRequired] int? RawInput,
    [property: JsonRequired] Guid? RollOperationId,
    [property: JsonRequired] string State,
    [property: JsonRequired] int? ModifierAtGain,
    [property: JsonRequired] int? AcceptedBase)
{
    /// <summary>The latest accepted correction receipt, when this gain was corrected.</summary>
    [JsonInclude]
    [JsonPropertyName("lastCorrectionOperationId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? LastCorrectionOperationId { get; init; }
}

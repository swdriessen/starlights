using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>One retained class answer and its current level.</summary>
public sealed record AuthoredClassEntry(
    [property: JsonRequired] Guid EntryId,
    [property: JsonRequired] string ClassElementId,
    [property: JsonRequired] string SelectionId,
    [property: JsonRequired] int Level,
    [property: JsonRequired] bool Active)
{
    // Not accepted in v1; v2 requires content and transaction validation.
    [JsonInclude]
    [JsonPropertyName("ownerEvidence")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal AuthoredOwnerEvidence? OwnerEvidence { get; init; }

    // v3 retains the original level-preview receipts for the complete entry.
    // Null is valid only for strict v1/v2 reads; v3 validation requires a
    // sorted, duplicate-free set.
    [JsonInclude]
    [JsonPropertyName("sourcePreviewOperationIds")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal IReadOnlyList<Guid>? SourcePreviewOperationIds { get; init; }
}

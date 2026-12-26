using System.Text.Json;
using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Strict, server-resolved preview evidence for one authored gain correction.</summary>
public sealed record AuthoredGainCorrectionPayload(
    [property: JsonRequired] int Version,
    [property: JsonRequired] Guid CharacterId,
    [property: JsonRequired] Guid OwnerId,
    [property: JsonRequired] string RulesetId,
    [property: JsonRequired] CharacterContentBinding Content,
    [property: JsonRequired] string RawPackSha256,
    [property: JsonRequired] Guid OperationId,
    [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] AuthoredGainCorrectionPayload.RequestIntent OriginalIntent,
    [property: JsonRequired] Guid EntryId,
    [property: JsonRequired] string ClassElementId,
    [property: JsonRequired] string SelectionId,
    [property: JsonRequired] string GrantId,
    [property: JsonRequired] string ElementId,
    [property: JsonRequired] int AttainedLevel,
    [property: JsonRequired] AuthoredHitPointGain Before,
    [property: JsonRequired] string ResolvedMethod,
    [property: JsonRequired] int ResolvedRawInput,
    [property: JsonRequired] int? ResolvedAcceptedBase,
    [property: JsonRequired] IReadOnlyList<AuthoredGainCorrectionPayload.EntrySourceSet> SourcePreviewSets)
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        NumberHandling = JsonNumberHandling.Strict
    };

    /// <summary>The normalized client intent used for the trusted operation fingerprint.</summary>
    public sealed record RequestIntent(
        [property: JsonRequired] Guid OperationId,
        [property: JsonRequired] long ExpectedRevision,
        [property: JsonRequired] CharacterContentBinding ExpectedContent,
        [property: JsonRequired] Guid GainId,
        [property: JsonRequired] string Method,
        [property: JsonRequired] int? RawInput);

    /// <summary>One retained entry's complete immutable source-preview set.</summary>
    public sealed record EntrySourceSet(
        [property: JsonRequired] Guid EntryId,
        [property: JsonRequired] IReadOnlyList<Guid> OperationIds);

    /// <summary>Serializes the canonical strict correction payload.</summary>
    public string Serialize()
    {
        return JsonSerializer.Serialize(this, _json);
    }

    /// <summary>Deserializes a correction payload without duplicate or unknown members.</summary>
    public static AuthoredGainCorrectionPayload Deserialize(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var payload = JsonSerializer.Deserialize<AuthoredGainCorrectionPayload>(json, _json)
            ?? throw new JsonException("The authored correction payload is missing.");
        if (payload.Before is null || payload.Version switch
            {
                1 => payload.Before.State != "accepted" || payload.ResolvedAcceptedBase is null,
                2 => payload.Before.State != "pending" || payload.ResolvedAcceptedBase is not null,
                _ => true
            })
        {
            throw new JsonException("The authored correction payload version or before-value is invalid.");
        }
        return payload;
    }

    /// <summary>Returns only normalized client intent for operation fingerprint verification.</summary>
    public JsonElement FingerprintIntent()
    {
        return JsonSerializer.SerializeToElement(OriginalIntent, _json);
    }
}

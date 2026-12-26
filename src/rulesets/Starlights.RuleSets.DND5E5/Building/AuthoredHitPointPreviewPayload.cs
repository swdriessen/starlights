using System.Text.Json;
using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Versioned, server-authored evidence for one authored level preview.</summary>
public sealed record AuthoredHitPointPreviewPayload(
    [property: JsonRequired] int Version,
    [property: JsonRequired] Guid CharacterId,
    [property: JsonRequired] Guid OwnerId,
    [property: JsonRequired] string RulesetId,
    [property: JsonRequired] CharacterContentBinding Content,
    [property: JsonRequired] string RawPackSha256,
    [property: JsonRequired] Guid OperationId,
    [property: JsonRequired] long ExpectedRevision,
    [property: JsonRequired] Guid EntryId,
    [property: JsonRequired] string ClassElementId,
    [property: JsonRequired] string SelectionId,
    [property: JsonRequired] string GrantId,
    [property: JsonRequired] string ElementId,
    [property: JsonRequired] int TargetLevel,
    [property: JsonRequired] AuthoredHitPointPreviewPayload.RequestIntent OriginalIntent,
    [property: JsonRequired] IReadOnlyList<AuthoredHitPointPreviewPayload.GainItem> Gains)
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        NumberHandling = JsonNumberHandling.Strict
    };

    /// <summary>The exact normalized request whose intent is fingerprinted.</summary>
    public sealed record RequestIntent(
        [property: JsonRequired] Guid OperationId,
        [property: JsonRequired] long ExpectedRevision,
        [property: JsonRequired] CharacterContentBinding ExpectedContent,
        [property: JsonRequired] Guid EntryId,
        [property: JsonRequired] int TargetLevel,
        [property: JsonRequired] IReadOnlyList<GainIntent> NewGains);

    /// <summary>One user-provided per-level method and raw input.</summary>
    public sealed record GainIntent(
        [property: JsonRequired] int AttainedLevel,
        [property: JsonRequired] string Method,
        [property: JsonRequired] int? RawInput);

    /// <summary>One server-allocated stable gain and resolved raw result.</summary>
    public sealed record GainItem(
        [property: JsonRequired] Guid GainId,
        [property: JsonRequired] int AttainedLevel,
        [property: JsonRequired] string Method,
        [property: JsonRequired] int RawInput);

    /// <summary>Serializes a complete payload using the canonical strict wire shape.</summary>
    public string Serialize()
    {
        return JsonSerializer.Serialize(this, _json);
    }

    /// <summary>Reads a strict payload without accepting duplicates, omissions or unknown fields.</summary>
    public static AuthoredHitPointPreviewPayload Deserialize(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        return JsonSerializer.Deserialize<AuthoredHitPointPreviewPayload>(json, _json)
            ?? throw new JsonException("The authored preview payload is missing.");
    }

    /// <summary>Copies the normalized intent for Character fingerprint verification.</summary>
    public JsonElement FingerprintIntent()
    {
        return JsonSerializer.SerializeToElement(OriginalIntent, _json);
    }
}

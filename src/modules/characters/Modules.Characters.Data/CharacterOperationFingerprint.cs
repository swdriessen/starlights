using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.Modules.Characters.Data;

/// <summary>Builds versioned, canonical fingerprints for neutral logical Character operations.</summary>
public static class CharacterOperationFingerprint
{
    private static readonly JsonSerializerOptions _serializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>Hashes the exact binding, revision, operation kind and complete user-supplied logical intent.</summary>
    public static string Create<TIntent>(
        Guid characterId,
        string operationKind,
        CharacterContentBinding? content,
        long expectedRevision,
        TIntent intent)
    {
        if (characterId == Guid.Empty || string.IsNullOrWhiteSpace(operationKind))
        {
            throw new ArgumentException("A valid operation identity and kind are required.");
        }

        ArgumentNullException.ThrowIfNull(intent);

        var envelope = new FingerprintEnvelope(
            2,
            characterId,
            operationKind,
            content?.PackId,
            content?.PackVersion,
            content?.CharacterElementId,
            expectedRevision,
            JsonSerializer.SerializeToElement(intent, intent.GetType(), _serializerOptions));
        var canonical = Canonicalize(JsonSerializer.SerializeToElement(envelope, _serializerOptions));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static string Canonicalize(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Object => "{" + string.Join(",", element.EnumerateObject()
                .OrderBy(property => property.Name, StringComparer.Ordinal)
                .Select(property => JsonSerializer.Serialize(property.Name) + ":" + Canonicalize(property.Value))) + "}",
            JsonValueKind.Array => "[" + string.Join(",", element.EnumerateArray().Select(Canonicalize)) + "]",
            _ => element.GetRawText()
        };
    }

    private sealed record FingerprintEnvelope(
        int FingerprintVersion,
        Guid CharacterId,
        string OperationKind,
        string? PackId,
        string? PackVersion,
        string? CharacterElementId,
        long ExpectedRevision,
        JsonElement Intent);
}

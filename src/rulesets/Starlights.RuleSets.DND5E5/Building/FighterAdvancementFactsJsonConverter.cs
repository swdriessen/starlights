using System.Text.Json;
using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Routes migrated facts through their strict codec without dropping immutable baseline metadata.
/// Legacy schemas retain their established serialized shape and persisted upcasting.
/// </summary>
internal sealed class FighterAdvancementFactsJsonConverter : JsonConverter<FighterAdvancementFacts>
{
    /// <summary>Creates the converter used by the advancement facts' serialization attribute.</summary>
    public FighterAdvancementFactsJsonConverter()
    {
    }

    /// <inheritdoc />
    public override FighterAdvancementFacts Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        var versionName = options.PropertyNamingPolicy?.ConvertName(nameof(FighterAdvancementFacts.Version))
            ?? nameof(FighterAdvancementFacts.Version);
        var versionSeen = false;
        JsonElement version = default;
        if (root.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in root.EnumerateObject())
            {
                if (!property.NameEquals(versionName))
                {
                    continue;
                }
                if (versionSeen)
                {
                    // Discriminator authority must be unambiguous even under permissive caller options.
                    // Reject before choosing a codec; last-property lookup could silently discard v5 metadata.
                    throw new JsonException("Saved Fighter advancement facts repeat the Version member.");
                }
                versionSeen = true;
                version = property.Value;
            }
        }
        if (versionSeen && version.ValueKind == JsonValueKind.Number
            && version.TryGetInt32(out var number) && number == 5)
        {
            return FighterMigratedFactsJson.Read(root, options);
        }

        var saved = root.Deserialize<LegacyFacts>(options)
            ?? throw new JsonException("Saved Fighter advancement facts cannot be null.");
        return new(saved.Version, saved.Entries, saved.ClassChoices, saved.HitPointGains, saved.AbilityIncreases);
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, FighterAdvancementFacts value, JsonSerializerOptions options)
    {
        if (value.Version == 5)
        {
            FighterMigratedFactsJson.Write(value, options).WriteTo(writer);
            return;
        }

        JsonSerializer.Serialize(writer, new LegacyFacts(value.Version, value.Entries, value.ClassChoices,
            value.HitPointGains, value.AbilityIncreases), options);
    }

    private sealed record LegacyFacts(
        int Version,
        IReadOnlyList<FighterAdvancementFacts.ClassEntry> Entries,
        IReadOnlyList<FighterAdvancementFacts.ClassChoice> ClassChoices,
        IReadOnlyList<FighterAdvancementFacts.HitPointGain> HitPointGains,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        IReadOnlyList<FighterAdvancementFacts.AbilityIncreaseDecision>? AbilityIncreases = null);
}

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Preserves the distinction between an absent legacy extension and an invalid explicit null.</summary>
internal sealed class BuildFactsJsonConverter : JsonConverter<BuildFacts>
{
    /// <inheritdoc />
    public override bool HandleNull => true;

    /// <inheritdoc />
    public override BuildFacts Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null!;
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Saved D&D build facts must be an object.");
        }

        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        var numericDecisionsSeen = false;
        var weaponAllocationsSeen = false;
        foreach (var property in root.EnumerateObject())
        {
            if (property.Name == nameof(BuildFacts.WeaponAllocations))
            {
                if (weaponAllocationsSeen || property.Value.ValueKind == JsonValueKind.Null)
                {
                    throw new JsonException("Saved D&D weapon allocations cannot be null or repeated.");
                }

                weaponAllocationsSeen = true;
            }
            if (property.Name == nameof(BuildFacts.FeatAbilityDecisions))
            {
                if (numericDecisionsSeen || property.Value.ValueKind == JsonValueKind.Null)
                {
                    throw new JsonException("Saved numeric feat decisions cannot be null or repeated.");
                }

                numericDecisionsSeen = true;
            }
            if (property.Name == nameof(BuildFacts.AuthoredAdvancement)
                && property.Value.ValueKind == JsonValueKind.Null)
            {
                throw new JsonException("Saved authored advancement facts cannot be explicitly null.");
            }
            if (property.Name == nameof(BuildFacts.AuthoredAdvancement)
                && property.Value.ValueKind == JsonValueKind.Object
                && property.Value.TryGetProperty(nameof(AuthoredAdvancementFacts.Entries), out var entries)
                && entries.ValueKind == JsonValueKind.Array)
            {
                var legacy = property.Value.TryGetProperty(nameof(AuthoredAdvancementFacts.Version), out var authoredVersion)
                    && authoredVersion.ValueKind == JsonValueKind.Number
                    && authoredVersion.TryGetInt32(out var authoredNumber) && authoredNumber == 1;
                foreach (var entry in entries.EnumerateArray())
                {
                    if (entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("ownerEvidence", out var evidence)
                        && (legacy || evidence.ValueKind == JsonValueKind.Null))
                    {
                        throw new JsonException("Saved authored owner evidence is invalid for this version.");
                    }
                }
            }
        }

        BuildFacts facts;
        try
        {
            facts = JsonSerializer.Deserialize<BuildFacts>(root, WithoutThisConverter(options))
                ?? throw new JsonException("Saved D&D build facts are invalid.");
        }
        catch (ArgumentException exception)
        {
            throw new JsonException("Saved D&D build facts contain an invalid value.", exception);
        }
        facts.AuthoredAdvancement?.ValidateStructure();
        return facts;
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, BuildFacts value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, value, WithoutThisConverter(options));
    }

    private static JsonSerializerOptions WithoutThisConverter(JsonSerializerOptions options)
    {
        var clone = new JsonSerializerOptions(options);
        for (var index = clone.Converters.Count - 1; index >= 0; index--)
        {
            if (clone.Converters[index] is BuildFactsJsonConverter)
            {
                clone.Converters.RemoveAt(index);
            }
        }

        return clone;
    }
}

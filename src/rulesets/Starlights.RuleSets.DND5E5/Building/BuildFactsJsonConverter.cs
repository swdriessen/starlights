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
        var advancementSeen = false;
        foreach (var property in root.EnumerateObject())
        {
            if (property.Name == nameof(BuildFacts.WieldIntents) && property.Value.ValueKind == JsonValueKind.Null)
            {
                throw new JsonException("Saved D&D wield intent cannot be explicitly null.");
            }
            if (property.Name != nameof(BuildFacts.Advancement))
            {
                continue;
            }

            if (advancementSeen)
            {
                throw new JsonException("Saved D&D build facts repeat the Advancement member.");
            }

            advancementSeen = true;
            if (property.Value.ValueKind == JsonValueKind.Null)
            {
                throw new JsonException("Saved D&D Advancement facts cannot be explicitly null.");
            }

            if (property.Value.ValueKind == JsonValueKind.Object
                && property.Value.TryGetProperty(nameof(FighterAdvancementFacts.Version), out var version)
                && version.ValueKind == JsonValueKind.Number
                && version.TryGetInt32(out var number) && number == 1
                && property.Value.TryGetProperty(nameof(FighterAdvancementFacts.AbilityIncreases), out _))
            {
                throw new JsonException("Version-1 advancement facts cannot contain numeric feat decisions.");
            }
        }

        var facts = JsonSerializer.Deserialize<BuildFacts>(root, WithoutThisConverter(options))
            ?? throw new JsonException("Saved D&D build facts are invalid.");
        var advancement = facts.Advancement;
        if (advancement is null)
        {
            return facts;
        }

        advancement.ValidateStructure();
        if (advancement.Version == 4)
        {
            return facts;
        }

        var upcast = advancement.UpcastPersisted();
        return new BuildFacts(
            facts.Choices,
            facts.Inputs,
            facts.Receipts,
            facts.ArmorId,
            facts.WeaponId,
            facts.AbilityGeneration,
            facts.OptionOverrides,
            facts.SourceIds,
            upcast,
            facts.WieldIntents);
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

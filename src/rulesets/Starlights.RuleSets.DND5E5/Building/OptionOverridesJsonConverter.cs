using System.Text.Json;
using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Preserves explicit null overrides for later pinned validation and omitted legacy defaults.
/// </summary>
internal sealed class OptionOverridesJsonConverter : JsonConverter<IReadOnlyDictionary<string, bool>>
{
    /// <summary>
    /// Creates the persisted option-override decoder.
    /// </summary>
    public OptionOverridesJsonConverter()
    {
    }

    /// <inheritdoc />
    public override bool HandleNull => true;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, bool> Read(ref Utf8JsonReader reader,
        Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return ExplicitNullOptionOverrides.Instance;
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("The saved D&D Character Option overrides must be an object.");
        }

        return JsonSerializer.Deserialize<Dictionary<string, bool>>(ref reader, options)
            ?? throw new JsonException("The saved D&D Character Option overrides are invalid.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, IReadOnlyDictionary<string, bool> value,
        JsonSerializerOptions options)
    {
        if (value is null)
        {
            throw new JsonException("The saved D&D Character Option overrides are invalid.");
        }

        writer.WriteStartObject();
        foreach (var pair in value)
        {
            writer.WriteBoolean(pair.Key, pair.Value);
        }

        writer.WriteEndObject();
    }
}

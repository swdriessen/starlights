using System.Text.Json;
using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Strictly decodes a persisted DND5E5 build stage.</summary>
internal sealed class BuildPartJsonConverter : JsonConverter<BuildPart>
{
    /// <inheritdoc />
    public override bool HandleNull => true;

    /// <inheritdoc />
    public override BuildPart Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            throw new InvalidSavedBuildCompositionException("The saved D&D build part is null.");
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("The saved D&D build part must be an object.");
        }

        using var document = JsonDocument.ParseValue(ref reader);
        JsonElement stageValue = default;
        var stageFound = false;
        var seenProperties = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (!seenProperties.Add(property.Name))
            {
                throw new JsonException($"The saved D&D build part repeats member '{property.Name}'.");
            }

            if (!string.Equals(property.Name, nameof(BuildPart.Stage), StringComparison.Ordinal))
            {
                throw new JsonException($"The saved D&D build part member '{property.Name}' is unsupported.");
            }

            stageFound = true;
            stageValue = property.Value;
        }

        if (!stageFound)
        {
            throw new JsonException("The saved D&D build part is missing Stage.");
        }

        if (stageValue.ValueKind == JsonValueKind.Null)
        {
            throw new InvalidSavedBuildCompositionException("The saved D&D build stage is null.");
        }

        if (stageValue.ValueKind != JsonValueKind.String)
        {
            throw new JsonException("The saved D&D build stage must be text.");
        }

        var stage = stageValue.GetString();
        if (stage != "awaiting-choices")
        {
            throw new InvalidSavedBuildCompositionException("The saved D&D build stage is invalid.");
        }

        return new BuildPart(stage!);
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, BuildPart value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartObject();
        if (!options.IgnoreReadOnlyProperties)
        {
            writer.WriteString(nameof(BuildPart.Stage), value.Stage);
        }

        writer.WriteEndObject();
    }
}

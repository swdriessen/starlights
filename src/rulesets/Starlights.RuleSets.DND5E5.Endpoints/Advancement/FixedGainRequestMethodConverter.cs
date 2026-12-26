using System.Text.Json;
using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>Reads only the explicit fixed method, never numeric or unnamed enum values.</summary>
public sealed class FixedGainRequestMethodConverter : JsonConverter<FixedGainMethod>
{
    /// <inheritdoc />
    public override FixedGainMethod Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String || reader.GetString() != "fixed")
        {
            throw new JsonException("The selected Hit Point gain method is unavailable.");
        }

        return FixedGainMethod.Fixed;
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, FixedGainMethod value, JsonSerializerOptions options)
    {
        if (value != FixedGainMethod.Fixed)
        {
            throw new JsonException("The selected Hit Point gain method is unavailable.");
        }

        writer.WriteStringValue("fixed");
    }
}

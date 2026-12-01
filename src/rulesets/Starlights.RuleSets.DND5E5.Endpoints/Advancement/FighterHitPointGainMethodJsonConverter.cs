using System.Text.Json;
using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>Reads and writes only the supported string names for DND Hit Point gain methods.</summary>
public sealed class FighterHitPointGainMethodJsonConverter : JsonConverter<FighterHitPointGainMethod>
{
    /// <inheritdoc />
    public override FighterHitPointGainMethod Read(
        ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("A supported Hit Point gain method is required.");
        }

        return reader.GetString() switch
        {
            "fixed" => FighterHitPointGainMethod.Fixed,
            "application-roll" => FighterHitPointGainMethod.ApplicationRoll,
            "physical-roll" => FighterHitPointGainMethod.PhysicalRoll,
            _ => throw new JsonException("The selected Hit Point gain method is unavailable.")
        };
    }

    /// <inheritdoc />
    public override void Write(
        Utf8JsonWriter writer, FighterHitPointGainMethod value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value switch
        {
            FighterHitPointGainMethod.Fixed => "fixed",
            FighterHitPointGainMethod.ApplicationRoll => "application-roll",
            FighterHitPointGainMethod.PhysicalRoll => "physical-roll",
            _ => throw new JsonException("The selected Hit Point gain method is unavailable.")
        });
    }
}

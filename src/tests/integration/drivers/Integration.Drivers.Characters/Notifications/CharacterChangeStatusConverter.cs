using System.Text.Json;
using System.Text.Json.Serialization;

namespace Starlights.Integration.Drivers.Characters.Notifications;

internal sealed class CharacterChangeStatusConverter : JsonConverter<CharacterChangeStatus>
{
    public CharacterChangeStatusConverter()
    {
    }

    public override CharacterChangeStatus Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType == JsonTokenType.String ? reader.GetString() switch
        {
            "pending" => CharacterChangeStatus.Pending,
            "ready" => CharacterChangeStatus.Ready,
            "failed" => CharacterChangeStatus.Failed,
            _ => throw new JsonException("The Character notification status is unsupported.")
        } : throw new JsonException("The Character notification status must be a lowercase string.");
    }

    public override void Write(Utf8JsonWriter writer, CharacterChangeStatus value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value switch
        {
            CharacterChangeStatus.Pending => "pending",
            CharacterChangeStatus.Ready => "ready",
            CharacterChangeStatus.Failed => "failed",
            _ => throw new JsonException("The Character notification status is unsupported.")
        });
    }
}

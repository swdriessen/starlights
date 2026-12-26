using System.Text.Json;
using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Building;

// Strict tagged JSON codec; declaration and transaction validation are separate.
internal sealed class AuthoredOwnerEvidenceJsonConverter : JsonConverter<AuthoredOwnerEvidence>
{
    public override bool HandleNull => true;

    public override AuthoredOwnerEvidence Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var fields = Fields(document.RootElement);
        var kind = Text(fields, "kind");
        var baseline = kind == "legacy-validation-baseline";
        if (kind is not ("captured-selection" or "legacy-validation-baseline")
            || !Exact(fields, baseline
                ? ["kind", "version", "rootElementId", "edges", "decisionRuleId", "grantId", "grantTargetElementId"]
                : ["kind", "version", "rootElementId", "edges", "decisionRuleId"])
            || fields["version"].ValueKind != JsonValueKind.Number
            || !fields["version"].TryGetInt32(out var version) || version != 1
            || fields["edges"].ValueKind != JsonValueKind.Array || fields["edges"].GetArrayLength() > 30)
        {
            throw new JsonException("The authored owner evidence is invalid.");
        }

        var edges = new List<AuthoredOwnerEdge>();
        foreach (var item in fields["edges"].EnumerateArray())
        {
            var edge = Fields(item);
            var edgeKind = Text(edge, "kind");
            var idName = edgeKind switch
            {
                "grant" => "ruleId",
                "option" => "offerId",
                "answer" => "selectionRuleId",
                _ => throw new JsonException("The authored owner edge kind is invalid.")
            };
            var targetName = edgeKind == "answer" ? "answerElementId" : "targetElementId";
            if (!Exact(edge, ["kind", idName, targetName]))
            {
                throw new JsonException("The authored owner edge fields are invalid.");
            }
            edges.Add(new(edgeKind, Text(edge, idName), Text(edge, targetName)));
        }
        try
        {
            var path = new AuthoredOwnerPath(Text(fields, "rootElementId"), edges, Text(fields, "decisionRuleId"));
            return baseline ? AuthoredOwnerEvidence.LegacyBaseline(path, Text(fields, "grantId"),
                Text(fields, "grantTargetElementId")) : AuthoredOwnerEvidence.Captured(path);
        }
        catch (ArgumentException exception)
        {
            throw new JsonException("The authored owner path is invalid.", exception);
        }
    }

    public override void Write(Utf8JsonWriter writer, AuthoredOwnerEvidence value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            throw new JsonException("The authored owner evidence cannot be null.");
        }
        writer.WriteStartObject();
        writer.WriteString("kind", value.Kind);
        writer.WriteNumber("version", 1);
        writer.WriteString("rootElementId", value.Path.RootElementId);
        writer.WritePropertyName("edges");
        writer.WriteStartArray();
        foreach (var edge in value.Path.Edges)
        {
            writer.WriteStartObject();
            writer.WriteString("kind", edge.Kind);
            writer.WriteString(edge.Kind switch { "grant" => "ruleId", "option" => "offerId", _ => "selectionRuleId" }, edge.Id);
            writer.WriteString(edge.Kind == "answer" ? "answerElementId" : "targetElementId", edge.TargetElementId);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteString("decisionRuleId", value.Path.DecisionRuleId);
        if (value.Kind == "legacy-validation-baseline")
        {
            writer.WriteString("grantId", value.GrantId);
            writer.WriteString("grantTargetElementId", value.GrantTargetElementId);
        }
        writer.WriteEndObject();
    }

    private static Dictionary<string, JsonElement> Fields(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("The authored owner value must be an object.");
        }
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var field in element.EnumerateObject())
        {
            if (!result.TryAdd(field.Name, field.Value))
            {
                throw new JsonException("The authored owner value repeats a field.");
            }
        }
        return result;
    }

    private static bool Exact(Dictionary<string, JsonElement> fields, string[] names)
    {
        return fields.Count == names.Length && names.All(fields.ContainsKey);
    }

    private static string Text(Dictionary<string, JsonElement> fields, string name)
    {
        if (!fields.TryGetValue(name, out var value) || value.ValueKind != JsonValueKind.String
            || value.GetString() is not { } text || string.IsNullOrWhiteSpace(text))
        {
            throw new JsonException("An authored owner value is missing a required string.");
        }
        return text;
    }
}

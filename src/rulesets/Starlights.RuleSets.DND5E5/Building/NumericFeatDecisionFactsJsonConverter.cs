using System.Text.Json;
using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Building;

// Strict structural codec only. The exact binding must separately validate each owner
// against retained entries, the content graph, and its numeric declaration.
internal sealed class NumericFeatDecisionFactsJsonConverter : JsonConverter<NumericFeatDecisionFacts>
{
    public override bool HandleNull => true;

    public override NumericFeatDecisionFacts Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = Fields(document.RootElement, "version", "decisions");
        if (Integer(root, "version") != 1 || root["decisions"].ValueKind != JsonValueKind.Array
            || root["decisions"].GetArrayLength() > 1024)
        {
            throw Invalid();
        }

        var decisions = new List<NumericFeatDecisionFacts.Decision>();
        foreach (var item in root["decisions"].EnumerateArray())
        {
            var fields = Fields(item, "owner", "decisionId", "increases");
            var owner = Fields(fields["owner"], "rootElementId", "edges");
            if (owner["edges"].ValueKind != JsonValueKind.Array || owner["edges"].GetArrayLength() > 30
                || fields["increases"].ValueKind != JsonValueKind.Array
                || fields["increases"].GetArrayLength() is < 1 or > 2)
            {
                throw Invalid();
            }

            var edges = new List<NumericFeatDecisionFacts.Edge>();
            foreach (var itemEdge in owner["edges"].EnumerateArray())
            {
                var edgeKind = Kind(itemEdge);
                if (edgeKind == "entry")
                {
                    var edge = Fields(itemEdge, "kind", "entryId");
                    if (!Guid.TryParseExact(Text(edge, "entryId"), "D", out var entryId) || entryId == Guid.Empty)
                    {
                        throw Invalid();
                    }
                    edges.Add(new(edgeKind, null, null, entryId));
                }
                else if (edgeKind is "grant" or "option" or "answer")
                {
                    var edge = Fields(itemEdge, "kind", "ruleId", "elementId");
                    edges.Add(new(edgeKind, Text(edge, "ruleId"), Text(edge, "elementId"), null));
                }
                else
                {
                    throw Invalid();
                }
            }

            var increases = new List<NumericFeatDecisionFacts.Increase>();
            foreach (var itemIncrease in fields["increases"].EnumerateArray())
            {
                var increase = Fields(itemIncrease, "abilityId", "amount");
                var amount = Integer(increase, "amount");
                if (amount is < 1 or > 2)
                {
                    throw Invalid();
                }
                increases.Add(new(Text(increase, "abilityId"), amount));
            }
            if (increases.Select(increase => increase.AbilityId).Distinct(StringComparer.Ordinal).Count() != increases.Count)
            {
                throw Invalid();
            }

            var decision = new NumericFeatDecisionFacts.Decision(
                new(Text(owner, "rootElementId"), edges), Text(fields, "decisionId"), increases);
            if (decisions.Any(existing => NumericFeatDecisionFacts.SameKey(existing, decision)))
            {
                throw Invalid();
            }
            decisions.Add(decision);
        }
        return new(decisions);
    }

    public override void Write(Utf8JsonWriter writer, NumericFeatDecisionFacts value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            throw Invalid();
        }
        writer.WriteStartObject();
        writer.WriteNumber("version", 1);
        writer.WriteStartArray("decisions");
        foreach (var decision in value.Decisions)
        {
            writer.WriteStartObject();
            writer.WriteStartObject("owner");
            writer.WriteString("rootElementId", decision.Owner.RootElementId);
            writer.WriteStartArray("edges");
            foreach (var edge in decision.Owner.Edges)
            {
                writer.WriteStartObject();
                writer.WriteString("kind", edge.Kind);
                if (edge.Kind == "entry")
                {
                    writer.WriteString("entryId", edge.EntryId!.Value);
                }
                else
                {
                    writer.WriteString("ruleId", edge.RuleId);
                    writer.WriteString("elementId", edge.ElementId);
                }
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteString("decisionId", decision.DecisionId);
            writer.WriteStartArray("increases");
            foreach (var increase in decision.Increases)
            {
                writer.WriteStartObject();
                writer.WriteString("abilityId", increase.AbilityId);
                writer.WriteNumber("amount", increase.Amount);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static string Kind(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw Invalid();
        }
        var kinds = element.EnumerateObject().Where(field => field.Name == "kind").ToArray();
        if (kinds.Length != 1 || kinds[0].Value.ValueKind != JsonValueKind.String
            || kinds[0].Value.GetString() is not { } kind)
        {
            throw Invalid();
        }
        return kind;
    }

    private static Dictionary<string, JsonElement> Fields(JsonElement element, params string[] expected)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw Invalid();
        }
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var field in element.EnumerateObject())
        {
            if (!expected.Contains(field.Name, StringComparer.Ordinal) || !result.TryAdd(field.Name, field.Value))
            {
                throw Invalid();
            }
        }
        return result.Count == expected.Length ? result : throw Invalid();
    }

    private static string Text(Dictionary<string, JsonElement> fields, string name)
    {
        return fields[name].ValueKind == JsonValueKind.String && fields[name].GetString() is { } value
            && !string.IsNullOrWhiteSpace(value) ? value : throw Invalid();
    }

    private static int Integer(Dictionary<string, JsonElement> fields, string name)
    {
        return fields[name].ValueKind == JsonValueKind.Number && fields[name].TryGetInt32(out var value)
            ? value : throw Invalid();
    }

    private static JsonException Invalid()
    {
        return new("Saved numeric feat decisions are structurally invalid.");
    }
}

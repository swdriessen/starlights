using System.Collections.ObjectModel;
using System.Text.Json;
using Starlights.RuleSets.Core.Content;

namespace Starlights.RuleSets.TEST;

/// <summary>
/// Explicitly interprets the test-only marker declaration without adding gameplay behavior.
/// </summary>
public sealed class TestContentPackInterpreter : IRulesetContentInterpreter<TestContentPack>
{
    private static readonly IReadOnlyDictionary<string, Func<JsonElement, string>> _propertyHandlers =
        new Dictionary<string, Func<JsonElement, string>>(StringComparer.Ordinal)
        {
            ["test-marker"] = ParseMarker
        };

    /// <inheritdoc />
    public string RulesetId => "TEST";

    /// <inheritdoc />
    public TestContentPack Interpret(ContentPackDocument document)
    {
        if (document.RulesetId != RulesetId)
        {
            throw Invalid();
        }

        document.ValidateInterpretationEnvelope();
        var markers = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var element in document.Elements.Values)
        {
            var raw = element.RawElement;
            if (raw.TryGetProperty("ability", out _) || raw.TryGetProperty("sheet", out _)
                || !raw.TryGetProperty("rules", out var rules)
                || rules.ValueKind != JsonValueKind.Array || rules.GetArrayLength() != 0)
            {
                throw Invalid();
            }

            if (!raw.TryGetProperty("properties", out var properties))
            {
                continue;
            }

            if (properties.ValueKind != JsonValueKind.Array)
            {
                throw Invalid();
            }

            foreach (var property in properties.EnumerateArray())
            {
                if (property.ValueKind != JsonValueKind.Object
                    || !property.TryGetProperty("kind", out var kindValue)
                    || kindValue.ValueKind != JsonValueKind.String
                    || !_propertyHandlers.TryGetValue(kindValue.GetString()!, out var handler)
                    || !markers.TryAdd(element.Id, handler(property)))
                {
                    throw Invalid();
                }
            }
        }

        return new TestContentPack(document.Id, document.Version,
            new ReadOnlyDictionary<string, string>(markers));
    }

    private static string ParseMarker(JsonElement property)
    {
        if (property.EnumerateObject().Any(field => field.Name is not ("kind" or "value"))
            || !property.TryGetProperty("value", out var value)
            || value.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw Invalid();
        }

        return value.GetString()!;
    }

    private static InvalidOperationException Invalid()
    {
        return new("TEST content contains an unsupported or invalid declaration.");
    }
}

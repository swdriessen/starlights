using System.Text.Json;
using Starlights.RuleSets.Core.Content.Components;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// Reads a D&amp;D Hit Point gain declaration.
/// </summary>
public sealed class HitPointGainComponentReader : IContentElementComponentReader
{
    /// <inheritdoc />
    public string FieldName => "hitPointGain";

    /// <inheritdoc />
    public IContentElementComponent Read(JsonElement value)
    {
        Fields(value, "mechanic", "scope", "target", "die", "fixed", "modifier", "starting");
        var mechanic = Required(value, "mechanic");
        Fields(mechanic, "id", "version");
        var scope = Required(value, "scope");
        Fields(scope, "kind", "progression", "subject");
        var version = Number(mechanic, "version");
        var die = Number(value, "die");
        var fixedGain = Number(value, "fixed");
        if (version < 1 || die < 1 || fixedGain < 1 || fixedGain > die)
        {
            throw Invalid();
        }

        return new HitPointGainComponent(
            new MechanicKey(Text(mechanic, "id"), version),
            Text(scope, "kind"), Text(scope, "progression"), Text(scope, "subject"),
            Text(value, "target"), die, fixedGain, Text(value, "modifier"), Text(value, "starting"));
    }

    private static void Fields(JsonElement value, params string[] allowed)
    {
        if (value.ValueKind != JsonValueKind.Object
            || value.EnumerateObject().Any(property => !allowed.Contains(property.Name, StringComparer.Ordinal)))
        {
            throw Invalid();
        }
    }

    private static JsonElement Required(JsonElement value, string name)
    {
        return value.TryGetProperty(name, out var result) ? result : throw Invalid();
    }

    private static string Text(JsonElement value, string name)
    {
        var result = Required(value, name);
        return result.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(result.GetString())
            ? result.GetString()! : throw Invalid();
    }

    private static int Number(JsonElement value, string name)
    {
        var result = Required(value, name);
        return result.ValueKind == JsonValueKind.Number && result.TryGetInt32(out var number)
            ? number : throw Invalid();
    }

    private static InvalidOperationException Invalid()
    {
        return new InvalidOperationException("The Hit Point gain declaration is invalid.");
    }
}

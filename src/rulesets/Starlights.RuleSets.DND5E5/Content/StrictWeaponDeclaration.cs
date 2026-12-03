using System.Text.Json;

namespace Starlights.RuleSets.DND5E5.Content;

internal static class StrictWeaponDeclaration
{
    internal static void Fields(JsonElement raw, params string[] allowed)
    {
        if (raw.ValueKind != JsonValueKind.Object)
        {
            throw Invalid();
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        if (raw.EnumerateObject().Any(property =>
            !allowed.Contains(property.Name, StringComparer.Ordinal) || !names.Add(property.Name)))
        {
            throw Invalid();
        }
    }

    internal static JsonElement Required(JsonElement raw, string name)
    {
        return raw.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : throw Invalid();
    }

    internal static string Text(JsonElement raw, string name)
    {
        var value = Required(raw, name);
        return value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()! : throw Invalid();
    }

    internal static int Integer(JsonElement raw, string name)
    {
        var value = Required(raw, name);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : throw Invalid();
    }

    internal static JsonElement[] Array(JsonElement raw, string name)
    {
        var value = Required(raw, name);
        return value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().ToArray() : throw Invalid();
    }

    internal static InvalidOperationException Invalid()
    {
        return new("The D&D weapon or hand declaration is unsupported or invalid.");
    }
}

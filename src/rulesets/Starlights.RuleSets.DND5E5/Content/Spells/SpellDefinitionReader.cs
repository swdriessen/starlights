using System.Text.Json;
using Starlights.RuleSets.Core.Content.Components;

namespace Starlights.RuleSets.DND5E5.Content.Spells;

/// <summary>
/// Reads the bounded DND5E5 properties.spell declaration into a typed component.
/// </summary>
public sealed class SpellDefinitionReader : IContentElementComponentReader
{
    /// <inheritdoc />
    public string FieldName => "spell";

    /// <inheritdoc />
    public IContentElementComponent Read(JsonElement value)
    {
        Fields(value, "spell", "level", "school", "castingTime", "range", "components",
            "duration", "ritual", "concentration");
        if (!value.TryGetProperty("level", out var level) || level.ValueKind != JsonValueKind.Number
            || !level.TryGetInt32(out var parsedLevel) || parsedLevel < 0)
        {
            throw Invalid("spell.level");
        }

        if (!value.TryGetProperty("components", out var components))
        {
            throw Invalid("spell.components");
        }

        Fields(components, "spell.components", "verbal", "somatic", "material");
        return new SpellDefinitionComponent(
            parsedLevel,
            Text(value, "school"),
            Text(value, "castingTime"),
            Text(value, "range"),
            new SpellComponents(
                Boolean(components, "verbal", required: true),
                Boolean(components, "somatic", required: true),
                components.TryGetProperty("material", out _) ? Text(components, "material") : null))
        {
            Duration = value.TryGetProperty("duration", out _) ? Text(value, "duration") : null,
            Ritual = Boolean(value, "ritual"),
            Concentration = Boolean(value, "concentration")
        };
    }

    private static void Fields(JsonElement value, string path, params string[] allowed)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw Invalid(path);
        }

        foreach (var property in value.EnumerateObject())
        {
            if (!allowed.Contains(property.Name, StringComparer.Ordinal))
            {
                throw Invalid($"{path}.{property.Name}");
            }
        }
    }

    private static string Text(JsonElement value, string name)
    {
        if (!value.TryGetProperty(name, out var text) || text.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(text.GetString()))
        {
            throw Invalid(name);
        }

        return text.GetString()!;
    }

    private static bool Boolean(JsonElement value, string name, bool required = false)
    {
        if (!value.TryGetProperty(name, out var boolean))
        {
            if (required)
            {
                throw Invalid(name);
            }

            return false;
        }

        if (boolean.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw Invalid(name);
        }

        return boolean.GetBoolean();
    }

    private static InvalidOperationException Invalid(string field)
    {
        return new($"DND5E5 spell definition contains an unsupported or invalid field: '{field}'.");
    }
}

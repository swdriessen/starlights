using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Rules;

internal static class RuleDeclaration
{
    internal static void Fields(JsonElement declaration, params string[] names)
    {
        if (declaration.ValueKind != JsonValueKind.Object
            || declaration.EnumerateObject().Any(property => !names.Contains(property.Name, StringComparer.Ordinal)))
        {
            throw Invalid();
        }
    }

    internal static void ValidateKind(JsonElement declaration, string kind)
    {
        if (Text(declaration, "kind") != kind)
        {
            throw Invalid();
        }
    }

    internal static string Text(JsonElement declaration, string field)
    {
        return OptionalText(declaration, field) ?? throw Invalid();
    }

    internal static string? OptionalText(JsonElement declaration, string field)
    {
        return declaration.TryGetProperty(field, out var value) && value.GetString() is { Length: > 0 } text
            ? text : null;
    }

    internal static int Count(JsonElement declaration)
    {
        return declaration.TryGetProperty("count", out var count) ? count.GetInt32() : 1;
    }

    internal static JsonElement? Requirement(JsonElement declaration)
    {
        return declaration.TryGetProperty("requirement", out var requirement) ? requirement.Clone() : null;
    }

    internal static ContentRuleReadException Invalid()
    {
        return new("The Rule contains an unsupported or invalid structural declaration.");
    }
}

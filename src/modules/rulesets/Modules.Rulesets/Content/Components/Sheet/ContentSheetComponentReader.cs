using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Components;

/// <summary>
/// Reads the currently supported neutral sheet presentation container.
/// </summary>
public sealed class ContentSheetComponentReader : IContentElementComponentReader
{
    /// <inheritdoc />
    public string FieldName => "sheet";

    /// <inheritdoc />
    public IContentElementComponent Read(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object
            || value.EnumerateObject().Any(property => property.Name is not ("entries" or "values"))
            || !value.TryGetProperty("entries", out var rawEntries)
            || rawEntries.ValueKind != JsonValueKind.Array)
        {
            throw Invalid();
        }

        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (value.TryGetProperty("values", out var rawValues))
        {
            if (rawValues.ValueKind != JsonValueKind.Object)
            {
                throw Invalid();
            }

            foreach (var binding in rawValues.EnumerateObject())
            {
                values.Add(binding.Name, binding.Value.Clone());
            }
        }

        var entries = new List<ContentSheetEntryDefinition>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rawEntry in rawEntries.EnumerateArray())
        {
            if (rawEntry.ValueKind != JsonValueKind.Object
                || rawEntry.EnumerateObject().Any(property =>
                    property.Name is not ("id" or "name" or "description" or "usage"))
                || !rawEntry.TryGetProperty("id", out var rawId)
                || rawId.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(rawId.GetString())
                || !ids.Add(rawId.GetString()!))
            {
                throw Invalid();
            }

            entries.Add(new(rawId.GetString()!, OptionalText(rawEntry, "name"),
                OptionalText(rawEntry, "description"), OptionalText(rawEntry, "usage")));
        }

        return new ContentSheetComponent(
            Array.AsReadOnly(entries.ToArray()),
            new System.Collections.ObjectModel.ReadOnlyDictionary<string, JsonElement>(values));
    }

    private static string? OptionalText(JsonElement entry, string property)
    {
        if (!entry.TryGetProperty(property, out var value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw Invalid();
        }

        return value.GetString();
    }

    private static InvalidOperationException Invalid()
    {
        return new("The sheet presentation declaration is invalid.");
    }
}

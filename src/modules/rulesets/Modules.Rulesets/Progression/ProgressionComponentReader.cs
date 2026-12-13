using System.Text.Json;
using Starlights.RuleSets.Core.Content.Components;

namespace Starlights.RuleSets.Core.Progression;

/// <summary>
/// Reads a named, bounded progression declaration.
/// </summary>
public sealed class ProgressionComponentReader : IContentElementComponentReader
{
    /// <inheritdoc />
    public string FieldName => "progression";

    /// <inheritdoc />
    public IContentElementComponent Read(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object
            || value.EnumerateObject().Any(property => property.Name is not ("key" or "minimum" or "maximum"))
            || !value.TryGetProperty("key", out var key)
            || key.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(key.GetString())
            || !value.TryGetProperty("minimum", out var minimum)
            || minimum.ValueKind != JsonValueKind.Number
            || !minimum.TryGetInt32(out var min)
            || !value.TryGetProperty("maximum", out var maximum)
            || maximum.ValueKind != JsonValueKind.Number
            || !maximum.TryGetInt32(out var max)
            || min > max)
        {
            throw new InvalidOperationException("The progression declaration is invalid.");
        }

        return new ProgressionComponent(new ProgressionDeclaration(key.GetString()!, min, max));
    }
}

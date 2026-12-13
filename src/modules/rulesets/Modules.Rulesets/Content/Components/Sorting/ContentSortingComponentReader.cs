using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Components;

/// <summary>
/// Reads a finite semantic sorting order.
/// </summary>
public sealed class ContentSortingComponentReader : IContentElementComponentReader
{
    /// <inheritdoc />
    public string FieldName => "sorting";

    /// <inheritdoc />
    public IContentElementComponent Read(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var order) || !double.IsFinite(order))
        {
            throw new InvalidOperationException("The Element sorting order is invalid.");
        }

        return new ContentSortingComponent(order);
    }
}

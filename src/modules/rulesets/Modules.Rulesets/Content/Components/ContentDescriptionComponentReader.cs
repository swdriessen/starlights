using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Components;

/// <summary>
/// Reads the common optional <c>description</c> Element field.
/// </summary>
public sealed class ContentDescriptionComponentReader : IContentElementComponentReader
{
    /// <inheritdoc />
    public string FieldName => "description";

    /// <inheritdoc />
    public IContentElementComponent Read(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw new InvalidOperationException("The content pack has invalid common metadata or Element structure.");
        }

        return new ContentDescriptionComponent(value.GetString()!);
    }
}

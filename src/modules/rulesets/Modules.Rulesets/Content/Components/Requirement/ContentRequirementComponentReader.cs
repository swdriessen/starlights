using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Components;

/// <summary>
/// Reads and clones an Element-level structured Requirement declaration.
/// </summary>
public sealed class ContentRequirementComponentReader : IContentElementComponentReader
{
    /// <inheritdoc />
    public string FieldName => "requirement";

    /// <inheritdoc />
    public IContentElementComponent Read(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("The Element Requirement is invalid.");
        }

        return new ContentRequirementComponent(value.Clone());
    }
}

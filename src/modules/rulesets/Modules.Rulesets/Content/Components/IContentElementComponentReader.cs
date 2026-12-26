using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Components;

/// <summary>
/// Reads one named Element field into its typed content component.
/// </summary>
public interface IContentElementComponentReader
{
    /// <summary>
    /// Gets the exact Element field this reader claims.
    /// </summary>
    string FieldName { get; }

    /// <summary>
    /// Reads the present field value into its component.
    /// </summary>
    /// <param name="value">The raw field value; the reader is invoked only when the field is present.</param>
    /// <returns>The parsed component.</returns>
    /// <exception cref="InvalidOperationException">The value is not a valid declaration for this component.</exception>
    IContentElementComponent Read(JsonElement value);
}

namespace Starlights.RuleSets.Core.Content.Components;

/// <summary>
/// Holds explicitly registered extension component readers for a content pack reader.
/// </summary>
/// <remarks>
/// Extensions are additive: the pack reader always includes the built-in
/// common readers, so a partial configuration cannot drop them. This type is
/// deliberately not an <see cref="IEnumerable{T}"/> so dependency injection
/// selects the extended reader constructor only when a host registers it
/// explicitly.
/// </remarks>
public sealed class ContentElementComponentReaders
{
    /// <summary>
    /// Creates a registration of extension component readers.
    /// </summary>
    /// <param name="extensions">The extension readers to add to the built-in common readers.</param>
    public ContentElementComponentReaders(params IContentElementComponentReader[] extensions)
    {
        Extensions = Array.AsReadOnly(extensions.ToArray());
    }

    /// <summary>
    /// Gets the registered extension readers in registration order.
    /// </summary>
    public IReadOnlyList<IContentElementComponentReader> Extensions { get; }
}

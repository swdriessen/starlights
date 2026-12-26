using System.Collections;

namespace Starlights.RuleSets.Core.Content;

/// <summary>
/// Provides ordinal exact lookup for content Elements by stable identity.
/// </summary>
/// <typeparam name="T">The indexed Element value type.</typeparam>
public sealed class ContentElementIndex<T> : IReadOnlyDictionary<string, T>
{
    private readonly Dictionary<string, T> _elements;

    private ContentElementIndex(Dictionary<string, T> elements)
    {
        _elements = elements;
    }

    /// <summary>
    /// Gets the Element with the exact stable identity.
    /// </summary>
    /// <param name="key">The stable identity.</param>
    public T this[string key] => _elements[key];

    /// <summary>
    /// Gets the indexed stable identities.
    /// </summary>
    public IEnumerable<string> Keys => _elements.Keys;

    /// <summary>
    /// Gets the indexed Elements.
    /// </summary>
    public IEnumerable<T> Values => _elements.Values;

    /// <summary>
    /// Gets the number of indexed Elements.
    /// </summary>
    public int Count => _elements.Count;

    /// <summary>
    /// Determines whether the exact stable identity is indexed.
    /// </summary>
    /// <param name="key">The stable identity.</param>
    public bool ContainsKey(string key)
    {
        return _elements.ContainsKey(key);
    }

    /// <summary>
    /// Attempts exact lookup by stable identity.
    /// </summary>
    /// <param name="key">The stable identity.</param>
    /// <param name="value">The Element associated with the exact identity, when found.</param>
    public bool TryGetValue(string key, out T value)
    {
        return _elements.TryGetValue(key, out value!);
    }

    /// <summary>
    /// Gets an enumerator over indexed stable identities and Elements.
    /// </summary>
    public IEnumerator<KeyValuePair<string, T>> GetEnumerator()
    {
        return _elements.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>
    /// Builds an immutable snapshot of Elements indexed by ordinal stable identity.
    /// </summary>
    public sealed class Builder
    {
        private readonly Dictionary<string, T> _elements = new(StringComparer.Ordinal);

        /// <summary>
        /// Adds an Element unless its exact stable identity is already indexed.
        /// </summary>
        /// <param name="id">The stable identity.</param>
        /// <param name="element">The Element value.</param>
        /// <returns><see langword="true"/> if added; otherwise, <see langword="false"/>.</returns>
        public bool TryAdd(string id, T element)
        {
            return _elements.TryAdd(id, element);
        }

        /// <summary>
        /// Creates an immutable snapshot of the Elements added so far.
        /// </summary>
        public ContentElementIndex<T> Build()
        {
            return new(new Dictionary<string, T>(_elements, StringComparer.Ordinal));
        }
    }
}

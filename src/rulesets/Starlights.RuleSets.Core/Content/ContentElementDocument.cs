using System.Text.Json;
using Starlights.RuleSets.Core.Content.Components;

namespace Starlights.RuleSets.Core.Content;

/// <summary>
/// Holds common Element identity, composable components and the original unevaluated declaration.
/// </summary>
public sealed class ContentElementDocument
{
    internal ContentElementDocument(string id, string name, string type, string rulesetId,
        IReadOnlyList<IContentElementComponent> components, string? sourceId, JsonElement rawElement,
        IReadOnlyList<string> tags)
    {
        Id = id;
        Name = name;
        Type = type;
        RulesetId = rulesetId;
        Components = components;
        SourceId = sourceId;
        RawElement = rawElement;
        Tags = tags;
    }

    /// <summary>
    /// Gets the exact stable Element identifier.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the Element display name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the content-defined Element type label.
    /// </summary>
    public string Type { get; }

    /// <summary>
    /// Gets validated author-defined tags in declaration order.
    /// </summary>
    public IReadOnlyList<string> Tags { get; }

    /// <summary>
    /// Gets the canonical registered Ruleset identifier.
    /// </summary>
    public string RulesetId { get; }

    /// <summary>
    /// Gets the components parsed by the registered component readers.
    /// </summary>
    public IReadOnlyList<IContentElementComponent> Components { get; }

    /// <summary>
    /// Gets the exact declared publication Source identifier, when present.
    /// </summary>
    public string? SourceId { get; }

    /// <summary>
    /// Gets the cloned original Element JSON, including unevaluated declarations.
    /// </summary>
    public JsonElement RawElement { get; }

    /// <summary>
    /// Reads a parsed component by its exact type, or null when absent.
    /// </summary>
    /// <typeparam name="T">The component type to read.</typeparam>
    /// <exception cref="InvalidOperationException">More than one component has the requested type.</exception>
    public T? GetComponent<T>() where T : class, IContentElementComponent
    {
        return Components.OfType<T>().SingleOrDefault();
    }
}

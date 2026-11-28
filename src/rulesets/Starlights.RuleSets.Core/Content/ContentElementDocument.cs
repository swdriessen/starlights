using System.Text.Json;

namespace Starlights.RuleSets.Core.Content;

/// <summary>
/// Holds common Element identity and the original unevaluated declaration.
/// </summary>
public sealed class ContentElementDocument
{
    internal ContentElementDocument(string id, string name, string type, string rulesetId, string? description,
        string? sourceId, JsonElement rawElement)
    {
        Id = id;
        Name = name;
        Type = type;
        RulesetId = rulesetId;
        Description = description;
        SourceId = sourceId;
        RawElement = rawElement;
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
    /// Gets the canonical registered Ruleset identifier.
    /// </summary>
    public string RulesetId { get; }

    /// <summary>
    /// Gets the optional common description.
    /// </summary>
    public string? Description { get; }

    /// <summary>
    /// Gets the exact declared publication Source identifier, when present.
    /// </summary>
    public string? SourceId { get; }

    /// <summary>
    /// Gets the cloned original Element JSON, including unevaluated declarations.
    /// </summary>
    public JsonElement RawElement { get; }
}

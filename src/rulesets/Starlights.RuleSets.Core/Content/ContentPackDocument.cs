using System.Text.Json;

namespace Starlights.RuleSets.Core.Content;

/// <summary>
/// Represents a commonly validated, Ruleset-neutral content pack document.
/// </summary>
public sealed class ContentPackDocument
{
    private static readonly HashSet<string> _rootFields = new(StringComparer.Ordinal)
    {
        "format", "id", "version", "name", "licence", "attribution", "sources", "elements"
    };

    private static readonly HashSet<string> _elementFields = new(StringComparer.Ordinal)
    {
        "id", "name", "type", "ruleset", "description", "rules", "ability", "properties", "sheet",
        "source", "requirement", "characterOptions", "optionDefault"
    };

    internal ContentPackDocument(string format, string id, string version, SemanticVersion semanticVersion,
        string name, string licence, string attribution, string rulesetId,
        IReadOnlyList<SourceDocument> sources, ContentElementIndex<ContentElementDocument> elements,
        string rawPackSha256, JsonElement rawPack)
    {
        Format = format;
        Id = id;
        Version = version;
        SemanticVersion = semanticVersion;
        Name = name;
        Licence = licence;
        Attribution = attribution;
        RulesetId = rulesetId;
        Sources = sources;
        Elements = elements;
        RawPackSha256 = rawPackSha256;
        RawPack = rawPack;
    }

    /// <summary>
    /// Gets the unchanged content format identifier.
    /// </summary>
    public string Format { get; }

    /// <summary>
    /// Gets the exact pack identifier.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the exact semantic version string from the pack.
    /// </summary>
    public string Version { get; }

    /// <summary>
    /// Gets the parsed semantic version used for validation and precedence.
    /// </summary>
    public SemanticVersion SemanticVersion { get; }

    /// <summary>
    /// Gets the pack display name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the required licence metadata.
    /// </summary>
    public string Licence { get; }

    /// <summary>
    /// Gets the required attribution metadata.
    /// </summary>
    public string Attribution { get; }

    /// <summary>
    /// Gets the single canonical Ruleset owner for the pack.
    /// </summary>
    public string RulesetId { get; }

    /// <summary>
    /// Gets the Sources declared in the pack, in declaration order.
    /// </summary>
    public IReadOnlyList<SourceDocument> Sources { get; }

    /// <summary>
    /// Gets the Elements indexed by exact ordinal stable identifier.
    /// </summary>
    public ContentElementIndex<ContentElementDocument> Elements { get; }

    /// <summary>
    /// Gets the SHA-256 digest of stream bytes, or UTF-8 bytes for a string input.
    /// </summary>
    public string RawPackSha256 { get; }

    /// <summary>
    /// Gets the cloned original pack JSON, preserving declarations and unknown catalog fields.
    /// </summary>
    public JsonElement RawPack { get; }

    /// <summary>
    /// Rejects unknown root or top-level Element fields for strict Ruleset interpretation.
    /// </summary>
    /// <exception cref="InvalidOperationException">The pack contains an unknown envelope field.</exception>
    public void ValidateInterpretationEnvelope()
    {
        if (RawPack.EnumerateObject().Any(property => !_rootFields.Contains(property.Name))
            || Elements.Values.Any(element =>
                element.RawElement.EnumerateObject().Any(property => !_elementFields.Contains(property.Name))))
        {
            throw new InvalidOperationException("The content pack contains an unsupported common envelope field.");
        }
    }
}

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Starlights.RuleSets.Core.Content.Components;
using Starlights.RuleSets.Core.Content.Rules;

namespace Starlights.RuleSets.Core.Content;

/// <summary>
/// Reads the shared pack envelope and validates common identity and ownership invariants.
/// </summary>
public sealed class ContentPackReader
{
    private readonly RulesetContentRegistry _rulesets;
    private readonly IReadOnlyList<IContentElementComponentReader> _componentReaders;
    private readonly IReadOnlySet<string> _componentFields;

    /// <summary>
    /// Creates a reader with the built-in common component readers.
    /// </summary>
    /// <param name="rulesets">The registry of explicitly supported Ruleset owners.</param>
    public ContentPackReader(RulesetContentRegistry rulesets)
        : this(rulesets, new ContentElementComponentReaders())
    {
    }

    /// <summary>
    /// Creates a reader with the built-in common component readers plus registered extensions.
    /// </summary>
    /// <param name="rulesets">The registry of explicitly supported Ruleset owners.</param>
    /// <param name="componentReaders">The additive extension component readers.</param>
    /// <exception cref="InvalidOperationException">A reader claims an invalid, duplicate or reserved field.</exception>
    public ContentPackReader(RulesetContentRegistry rulesets, ContentElementComponentReaders componentReaders)
    {
        _rulesets = rulesets;
        var readers = new List<IContentElementComponentReader>
        {
            new ContentDescriptionComponentReader(),
            new ContentRulesComponentReader(),
            new ContentRequirementComponentReader(),
            new ContentSheetComponentReader(),
            new ContentSortingComponentReader()
        };
        readers.AddRange(componentReaders.Extensions);
        var fields = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reader in readers)
        {
            if (string.IsNullOrWhiteSpace(reader.FieldName)
                || ContentPackDocument.BaseElementFields.Contains(reader.FieldName)
                || !fields.Add(reader.FieldName))
            {
                throw new InvalidOperationException(
                    "A content component reader claims an invalid, reserved or already claimed Element field.");
            }
        }

        _componentReaders = readers;
        _componentFields = fields;
    }
    /// <summary>
    /// Reads a JSON pack and validates its common format, metadata, Elements and owner.
    /// </summary>
    /// <param name="json">The serialized content pack.</param>
    /// <returns>The common validated pack document.</returns>
    public ContentPackDocument Read(string json)
    {
        return Read(json, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json))));
    }

    /// <summary>
    /// Reads a pack stream while retaining the digest of its original bytes.
    /// </summary>
    /// <param name="stream">The stream containing the serialized content pack.</param>
    /// <returns>The common validated pack document.</returns>
    public ContentPackDocument Read(Stream stream)
    {
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var hash = Convert.ToHexString(SHA256.HashData(buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length))));
        buffer.Position = 0;
        using var reader = new StreamReader(buffer, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return Read(reader.ReadToEnd(), hash);
    }

    private ContentPackDocument Read(string json, string rawPackSha256)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw Invalid();
        }

        var format = RequiredText(root, "format");
        if (format != "starlights-content/1")
        {
            throw new InvalidOperationException("Unsupported content format.");
        }

        var id = RequiredText(root, "id");
        var version = RequiredText(root, "version");
        if (!SemanticVersion.TryParse(version, out var semanticVersion))
        {
            throw new InvalidOperationException("The content pack version is not a valid semantic version.");
        }

        var name = RequiredText(root, "name");
        var licence = RequiredText(root, "licence");
        var attribution = RequiredText(root, "attribution");
        var sourcesDeclared = root.TryGetProperty("sources", out var rawSources);
        var sources = new List<SourceDocument>();
        var sourceIds = new HashSet<string>(StringComparer.Ordinal);
        if (sourcesDeclared)
        {
            if (rawSources.ValueKind != JsonValueKind.Array)
            {
                throw Invalid();
            }

            foreach (var rawSource in rawSources.EnumerateArray())
            {
                if (rawSource.ValueKind != JsonValueKind.Object
                    || rawSource.EnumerateObject().Any(property => property.Name is not ("id" or "name")))
                {
                    throw Invalid();
                }

                var source = new SourceDocument(RequiredText(rawSource, "id"), RequiredText(rawSource, "name"));
                if (!sourceIds.Add(source.Id))
                {
                    throw new InvalidOperationException("Content contains duplicate Source identities.");
                }

                sources.Add(source);
            }
        }

        if (!root.TryGetProperty("elements", out var rawElements) || rawElements.ValueKind != JsonValueKind.Array)
        {
            throw Invalid();
        }

        var builder = new ContentElementIndex<ContentElementDocument>.Builder();
        string? packRulesetId = null;
        foreach (var rawElement in rawElements.EnumerateArray())
        {
            if (rawElement.ValueKind != JsonValueKind.Object)
            {
                throw Invalid();
            }

            var elementId = RequiredText(rawElement, "id");
            var elementName = RequiredText(rawElement, "name");
            var type = RequiredText(rawElement, "type");
            var declaredRulesetId = RequiredText(rawElement, "ruleset");
            var canonicalRulesetId = _rulesets.GetRequiredRulesetId(declaredRulesetId);
            var components = new List<IContentElementComponent>();
            if (!rawElement.TryGetProperty("rules", out _))
            {
                throw Invalid();
            }
            foreach (var componentReader in _componentReaders)
            {
                if (rawElement.TryGetProperty(componentReader.FieldName, out var componentValue))
                {
                    components.Add(componentReader.Read(componentValue));
                }
            }

            if (rawElement.TryGetProperty("properties", out var properties)
                && properties.ValueKind == JsonValueKind.Object)
            {
                var propertyReaders = _rulesets.GetPropertyReaders(canonicalRulesetId);
                foreach (var property in properties.EnumerateObject())
                {
                    if (!propertyReaders.TryGetValue(property.Name, out var propertyReader))
                    {
                        throw new InvalidOperationException(
                            $"Ruleset '{canonicalRulesetId}' does not support property '{property.Name}'.");
                    }

                    components.Add(propertyReader.Read(property.Value));
                }
            }

            var sourceId = OptionalText(rawElement, "source");
            if (sourceId is not null && string.IsNullOrWhiteSpace(sourceId))
            {
                throw Invalid();
            }

            if (sourcesDeclared)
            {
                if (sourceId is null || !sourceIds.Contains(sourceId))
                {
                    throw new InvalidOperationException("Content Element references a missing or unknown Source.");
                }
            }
            else if (rawElement.TryGetProperty("source", out _))
            {
                throw new InvalidOperationException("Content Element Source metadata requires a pack Sources declaration.");
            }

            var tags = Array.Empty<string>();
            if (rawElement.TryGetProperty("tags", out var rawTags))
            {
                if (rawTags.ValueKind != JsonValueKind.Array)
                {
                    throw Invalid();
                }

                var entries = rawTags.EnumerateArray().ToArray();
                if (entries.Any(entry => entry.ValueKind != JsonValueKind.String
                    || string.IsNullOrWhiteSpace(entry.GetString())))
                {
                    throw Invalid();
                }

                tags = entries.Select(entry => entry.GetString()!).ToArray();
            }

            var element = new ContentElementDocument(elementId, elementName, type, canonicalRulesetId,
                Array.AsReadOnly(components.ToArray()), sourceId, rawElement.Clone(), Array.AsReadOnly(tags));
            if (!builder.TryAdd(elementId, element))
            {
                throw new InvalidOperationException("Content contains duplicate Element identities.");
            }

            if (packRulesetId is not null && packRulesetId != canonicalRulesetId)
            {
                throw new InvalidOperationException("Content pack Elements must have one registered Ruleset owner.");
            }

            packRulesetId = canonicalRulesetId;
        }

        if (packRulesetId is null)
        {
            throw new InvalidOperationException("A content pack must contain Elements owned by one registered Ruleset.");
        }

        return new ContentPackDocument(format, id, version, semanticVersion, name, licence, attribution,
            packRulesetId, Array.AsReadOnly(sources.ToArray()), builder.Build(), _componentFields,
            rawPackSha256, root.Clone());
    }

    private static string RequiredText(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw Invalid();
        }

        return value.GetString()!;
    }

    private static string? OptionalText(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw Invalid();
        }

        return value.GetString();
    }

    private static InvalidOperationException Invalid()
    {
        return new("The content pack has invalid common metadata or Element structure.");
    }
}

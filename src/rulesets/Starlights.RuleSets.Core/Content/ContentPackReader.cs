using System.Text.Json;

namespace Starlights.RuleSets.Core.Content;

/// <summary>
/// Reads the shared pack envelope and validates common identity and ownership invariants.
/// </summary>
/// <param name="rulesets">The registry of explicitly supported Ruleset owners.</param>
public sealed class ContentPackReader(RulesetContentRegistry rulesets)
{
    /// <summary>
    /// Reads a JSON pack and validates its common format, metadata, Elements and owner.
    /// </summary>
    /// <param name="json">The serialized content pack.</param>
    /// <returns>The common validated pack document.</returns>
    public ContentPackDocument Read(string json)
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
            var canonicalRulesetId = rulesets.GetRequiredRulesetId(declaredRulesetId);
            var description = OptionalText(rawElement, "description");
            var element = new ContentElementDocument(elementId, elementName, type, canonicalRulesetId,
                description, rawElement.Clone());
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
            packRulesetId, builder.Build(), root.Clone());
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

    private static InvalidOperationException Invalid() =>
        new("The content pack has invalid common metadata or Element structure.");
}

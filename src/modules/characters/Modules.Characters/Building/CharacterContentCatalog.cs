using System.Reflection;
using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;

namespace Starlights.Modules.Characters.Building;

/// <summary>Loads the bounded creation subset of explicitly bundled versioned content.</summary>
public sealed class CharacterContentCatalog
{
    private readonly List<CharacterCreationOption> _options = [];
    private readonly Dictionary<(string Id, string Version), ContentPackDocument> _packs = [];
    private readonly ContentPackReader _reader;
    private readonly CharacterRulesets _characterRulesets;

    /// <summary>
    /// Creates a catalog after confirming that its Ruleset registrations are paired.
    /// </summary>
    /// <param name="reader">The shared content reader.</param>
    /// <param name="contentRulesets">The common content registration registry.</param>
    /// <param name="characterRulesets">The Character composition registry.</param>
    /// <param name="registrations">The typed Character/content registration pairs.</param>
    /// <param name="services">The host service provider containing the closed typed services.</param>
    public CharacterContentCatalog(ContentPackReader reader, RulesetContentRegistry contentRulesets,
        CharacterRulesets characterRulesets, IEnumerable<CharacterContentRegistration> registrations,
        IServiceProvider services)
    {
        _reader = reader;
        _characterRulesets = characterRulesets;
        var pairedIds = registrations.Select(registration =>
            registration.Validate(services, contentRulesets, characterRulesets)).ToArray();
        if (pairedIds.Distinct(StringComparer.Ordinal).Count() != pairedIds.Length
            || !pairedIds.ToHashSet(StringComparer.Ordinal).SetEquals(contentRulesets.RulesetIds)
            || !pairedIds.ToHashSet(StringComparer.Ordinal).SetEquals(characterRulesets.RulesetIds))
        {
            throw new InvalidOperationException("Character and content Ruleset registrations must match exactly.");
        }
    }

    /// <summary>Gets the validated creation options without mutable catalog access.</summary>
    public IReadOnlyList<CharacterCreationOption> Options => _options
        .GroupBy(option => (option.RulesetId, option.Content.PackId, option.Content.CharacterElementId))
        .Select(group => group
            .OrderByDescending(option => SemanticVersion.Parse(option.Content.PackVersion))
            .ThenBy(option => option.Content.PackVersion, StringComparer.Ordinal)
            .First())
        .ToArray();

    /// <summary>
    /// Gets every available exact binding, including versions not selected for new Characters.
    /// </summary>
    public IReadOnlyList<CharacterCreationOption> AvailableOptions => _options.ToArray();

    /// <summary>Reads the exact pinned pack; callers never substitute a current version.</summary>
    public JsonElement GetPack(CharacterContentBinding binding)
    {
        return GetContentPackDocument(binding).RawPack.Clone();
    }

    /// <summary>
    /// Reads the exact common document for Ruleset interpretation.
    /// </summary>
    /// <param name="binding">The exact Character content pin.</param>
    /// <returns>The shared validated document for that exact pack version.</returns>
    public ContentPackDocument GetContentPackDocument(CharacterContentBinding binding)
    {
        return _packs[(binding.PackId, binding.PackVersion)];
    }

    /// <summary>Loads an embedded pack, surfacing missing content rather than inventing defaults.</summary>
    public void AddEmbeddedPack(Assembly assembly, string resourceName)
    {
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException("A bundled Character content resource is missing.");
        AddPack(_reader.Read(stream));
    }

    /// <summary>Validates pack identities and Character bindings while retaining unevaluated declarations.</summary>
    public void AddPack(string json)
    {
        AddPack(_reader.Read(json));
    }

    private void AddPack(ContentPackDocument pack)
    {
        _characterRulesets.GetRequired(pack.RulesetId);
        if (_packs.ContainsKey((pack.Id, pack.Version)))
        {
            throw new InvalidOperationException("Bundled content duplicates an exact pack identity.");
        }

        var additions = new List<(string RulesetId, string Name, CharacterContentBinding Content, JsonElement Definition)>();
        foreach (var element in pack.Elements.Values)
        {
            if (element.Type != "character")
            {
                continue;
            }

            var definition = element.RawElement;
            if (!definition.TryGetProperty("rules", out var rules) || rules.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidOperationException("Character Rules must be an array.");
            }
            var binding = new CharacterContentBinding(pack.Id, pack.Version, element.Id);
            additions.Add((element.RulesetId, element.Name, binding, definition));
        }
        if (additions.Count == 0 || additions.Any(option => _options.Any(existing => existing.Content == option.Content)))
        {
            throw new InvalidOperationException("Bundled content has no Character Element or duplicates an existing binding.");
        }

        _packs.Add((pack.Id, pack.Version), pack);
        _options.AddRange(additions.Select(option => new CharacterCreationOption(option.RulesetId, option.Name,
            pack.Name, option.Content, option.Definition.Clone())));
    }

    /// <summary>Requires an existing exact binding, never a newer version.</summary>
    public CharacterCreationOption GetRequired(string rulesetId, CharacterContentBinding binding)
    {
        return _options.SingleOrDefault(option => option.RulesetId == rulesetId && option.Content == binding)
                ?? throw new InvalidOperationException("The Character's pinned content is unavailable.");
    }
}

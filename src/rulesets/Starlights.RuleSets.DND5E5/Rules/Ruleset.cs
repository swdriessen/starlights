using System.Text.Json;
using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Rules;

/// <summary>
/// Owns DND5E5 initialization, structural validation, and persisted composition decoding.
/// </summary>
public sealed class Ruleset : ICharacterRuleset, IPersistedCharacterCompositionDecoder
{
    private static readonly JsonSerializerOptions PersistedCompositionOptions = CreatePersistedCompositionOptions();

    /// <inheritdoc />
    public string Id => "DND5E5";

    /// <inheritdoc />
    public Type CompositionType => typeof(CharacterComposition);

    /// <inheritdoc />
    public ICharacterComposition Initialize(CharacterContentBinding content)
    {
        return new CharacterComposition(new BuildPart("awaiting-choices"),
                content.PackId == "srd-5.2.1" && content.PackVersion == "0.2.0" ? BuildFacts.Empty : null);
    }

    /// <inheritdoc />
    public void Validate(ICharacterComposition composition)
    {
        if (composition is not CharacterComposition { Build.Stage: "awaiting-choices" })
        {
            throw new InvalidSavedBuildCompositionException("The saved D&D build composition is invalid.");
        }
    }

    /// <inheritdoc />
    public ICharacterComposition DeserializePersistedComposition(string json)
    {
        var composition = JsonSerializer.Deserialize<CharacterComposition>(json, PersistedCompositionOptions);
        return composition ?? throw new JsonException("Saved Character composition is invalid.");
    }

    private static JsonSerializerOptions CreatePersistedCompositionOptions()
    {
        var options = new JsonSerializerOptions
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowDuplicateProperties = false,
            RespectRequiredConstructorParameters = true
        };
        options.Converters.Add(new BuildPartJsonConverter());
        options.Converters.Add(new BuildFactsAbilityGenerationJsonConverter());
        options.Converters.Add(new OptionOverridesJsonConverter());
        return options;
    }
}

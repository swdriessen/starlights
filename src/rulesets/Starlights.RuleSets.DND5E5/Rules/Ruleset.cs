using System.Text.Json;
using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Rules;

/// <summary>
/// Owns DND5E5 initialization, structural validation, and persisted composition decoding.
/// </summary>
public sealed class Ruleset : ICharacterRuleset, IContentBoundCharacterCompositionValidator,
    IRequiredCompositionContentValidation, IPersistedCharacterCompositionDecoder,
    IRequiredContextualCompositionContentValidation
{
    private static readonly JsonSerializerOptions _persistedCompositionOptions = CreatePersistedCompositionOptions();
    private static readonly CharacterCapabilityKey _f05AdvancementValidatorKey = new(
        "DND5E5", "srd-5.2.1-f05", "1.0.0", "srd521:character:default",
        "character-advancement", 1);
    private static readonly CharacterCapabilityKey _f05SuccessorAdvancementValidatorKey = new(
        "DND5E5", "srd-5.2.1-f05", "1.1.0", "srd521:character:default",
        "character-advancement", 1);
    private static readonly CharacterCapabilityKey _f05WeaponAdvancementValidatorKey = new(
        "DND5E5", "srd-5.2.1-f05", "1.2.0", "srd521:character:default",
        "character-advancement", 1);
    private static readonly CharacterCapabilityKey _f05FighterSuccessorValidatorKey = new(
        "DND5E5", "srd-5.2.1-f05", "1.3.0", "srd521:character:default",
        "character-advancement", 1);
    private static readonly IReadOnlyList<CharacterCapabilityKey> _requiredCompositionValidators =
        Array.AsReadOnly(new[] { _f05AdvancementValidatorKey, _f05SuccessorAdvancementValidatorKey,
            _f05WeaponAdvancementValidatorKey, _f05FighterSuccessorValidatorKey });

    /// <inheritdoc />
    public string Id => "DND5E5";

    /// <inheritdoc />
    public Type CompositionType => typeof(CharacterComposition);

    /// <inheritdoc />
    public IReadOnlyList<CharacterCapabilityKey> RequiredValidatorKeys => _requiredCompositionValidators;

    /// <inheritdoc />
    public CharacterCapabilityKey? RequiredContextualValidatorFor(CharacterContentBinding content)
    {
        return content == _f05FighterSuccessorValidatorKey.Content ? _f05FighterSuccessorValidatorKey : null;
    }

    /// <inheritdoc />
    public CharacterCapabilityKey? RequiredValidatorFor(CharacterContentBinding content)
    {
        return IsF05Binding(content) ? _f05AdvancementValidatorKey
                : IsF05SuccessorBinding(content) ? content.PackVersion switch
                {
                    "1.1.0" => _f05SuccessorAdvancementValidatorKey,
                    "1.2.0" => _f05WeaponAdvancementValidatorKey,
                    "1.3.0" => _f05FighterSuccessorValidatorKey,
                    _ => null
                } : null;
    }

    /// <inheritdoc />
    public ICharacterComposition Initialize(CharacterContentBinding content)
    {
        var advancement = IsF05Binding(content) ? FighterAdvancementFacts.Empty
            : IsF05SuccessorBinding(content) ? FighterAdvancementFacts.EmptySuccessor : null;
        BuildFacts? facts = content.PackId == "srd-5.2.1" && content.PackVersion == "0.2.0"
            ? BuildFacts.Empty
            : advancement is null
                ? null
                : new BuildFacts(BuildFacts.Empty.Choices, BuildFacts.Empty.Inputs, BuildFacts.Empty.Receipts,
                    null, null, sourceIds: ["source:srd-5.2.1"], advancement: advancement,
                    wieldIntents: content.PackVersion is "1.2.0" or "1.3.0" ? [] : null);
        return new CharacterComposition(new BuildPart("awaiting-choices"), facts);
    }

    /// <inheritdoc />
    public void Validate(ICharacterComposition composition)
    {
        if (composition is not CharacterComposition { Build.Stage: "awaiting-choices" } dndComposition)
        {
            throw new InvalidSavedBuildCompositionException("The saved D&D build composition is invalid.");
        }

        dndComposition.Facts?.Advancement?.ValidateStructure();
        ValidateWieldIntentStructure(dndComposition.Facts?.WieldIntents);
    }

    /// <inheritdoc />
    public void Validate(CharacterContentBinding content, ICharacterComposition composition)
    {
        Validate(composition);
        var dndComposition = (CharacterComposition)composition;
        var wieldIntents = dndComposition.Facts?.WieldIntents;
        if ((IsF05SuccessorBinding(content) && content.PackVersion is "1.2.0" or "1.3.0") != (wieldIntents is not null))
        {
            throw new InvalidSavedBuildCompositionException("Saved D&D wield intent does not match the exact content binding.");
        }
        if (dndComposition.Facts?.Advancement is { Version: 2 } && !IsF05SuccessorBinding(content))
        {
            throw new InvalidSavedBuildCompositionException(
                "Version-2 Fighter advancement requires its exact successor content binding.");
        }

        if (IsF05Binding(content) || IsF05SuccessorBinding(content))
        {
            var expectedVersion = IsF05Binding(content) ? 1 : 2;
            if (dndComposition.Facts?.Advancement is not { } advancement
                || !(advancement.MatchesPinnedFactVersion(expectedVersion)
                    || advancement.Version == 5 && content == advancement.MigrationBaseline!.Approval.Target.Content)
                || expectedVersion == 1 && advancement.AbilityIncreases is { Count: > 0 })
            {
                throw new InvalidSavedBuildCompositionException(
                    "Saved D&D advancement facts do not match the exact F05 content binding.");
            }

            advancement.ValidateStructure();
            return;
        }

        if (IsEstablishedLegacyBinding(content) && dndComposition.Facts?.Advancement is not null)
        {
            throw new InvalidSavedBuildCompositionException(
                "Saved D&D advancement facts are not supported by this established legacy content binding.");
        }
    }

    /// <inheritdoc />
    public ICharacterComposition DeserializePersistedComposition(string json)
    {
        var composition = JsonSerializer.Deserialize<CharacterComposition>(json, _persistedCompositionOptions);
        return composition ?? throw new JsonException("Saved Character composition is invalid.");
    }

    private static void ValidateWieldIntentStructure(IReadOnlyList<WieldIntent>? intents)
    {
        // These are existing content-independent invariants. Apply them also at
        // the structural boundary, before an unsupported origin is classified;
        // exact-pin applicability remains exclusively in the bound validator.
        if (intents is not null && (intents.Any(intent => intent is null
            || string.IsNullOrWhiteSpace(intent.OwnedItemId) || intent.HandIds is null
            || intent.HandIds.Count is < 1 or > 2 || intent.HandIds.Any(string.IsNullOrWhiteSpace)
            || intent.HandIds.Distinct(StringComparer.Ordinal).Count() != intent.HandIds.Count)
            || intents.Select(intent => intent.OwnedItemId).Distinct(StringComparer.Ordinal).Count() != intents.Count))
        {
            throw new InvalidSavedBuildCompositionException("Saved D&D wield intent structure is invalid.");
        }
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
        options.Converters.Add(new BuildFactsJsonConverter());
        options.Converters.Add(new BuildFactsAbilityGenerationJsonConverter());
        options.Converters.Add(new OptionOverridesJsonConverter());
        return options;
    }

    private static bool IsF05Binding(CharacterContentBinding content)
    {
        return content.PackId == "srd-5.2.1-f05"
                && content.PackVersion == "1.0.0"
                && content.CharacterElementId == "srd521:character:default";
    }

    private static bool IsF05SuccessorBinding(CharacterContentBinding content)
    {
        return content.PackId == "srd-5.2.1-f05"
                && content.PackVersion is "1.1.0" or "1.2.0" or "1.3.0"
                && content.CharacterElementId == "srd521:character:default";
    }

    private static bool IsEstablishedLegacyBinding(CharacterContentBinding content)
    {
        return content.PackId == "srd-5.2.1"
                && content.PackVersion is "0.1.0" or "0.2.0"
                && content.CharacterElementId == "srd521:character:default";
    }
}

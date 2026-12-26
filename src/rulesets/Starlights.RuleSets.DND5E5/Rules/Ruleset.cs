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
    IRequiredContextualCompositionContentValidation, IRequiredOperationEvidenceValidation
{
    private static readonly JsonSerializerOptions _persistedCompositionOptions = CreatePersistedCompositionOptions();
    private readonly IReadOnlyList<CharacterCapabilityKey> _requiredValidators;
    private readonly IReadOnlyDictionary<CharacterContentBinding, CharacterCapabilityKey> _authoredKeys;
    private readonly HashSet<CharacterContentBinding> _numericFeatBindings;
    private readonly HashSet<CharacterContentBinding> _weaponAllocationBindings;

    /// <summary>Creates a policy without authored validator identities.</summary>
    public Ruleset() : this(new AuthoredCapabilityKeys([]))
    {
    }

    /// <summary>Creates a policy with explicitly configured authored validator identities.</summary>
    public Ruleset(AuthoredCapabilityKeys authoredKeys)
    {
        ArgumentNullException.ThrowIfNull(authoredKeys);
        if (authoredKeys.Keys.Any(key => IsRetiredPack(key.Content)))
        {
            throw new InvalidOperationException("An authored capability cannot replace an F05 binding.");
        }

        _authoredKeys = new System.Collections.ObjectModel.ReadOnlyDictionary<CharacterContentBinding, CharacterCapabilityKey>(
            authoredKeys.Keys.ToDictionary(key => key.Content));
        _requiredValidators = Array.AsReadOnly(authoredKeys.Keys.ToArray());
        _numericFeatBindings = authoredKeys.NumericFeatBindings.ToHashSet();
        _weaponAllocationBindings = authoredKeys.WeaponAllocationBindings.ToHashSet();
    }

    /// <inheritdoc />
    public string Id => "DND5E5";

    /// <inheritdoc />
    public Type CompositionType => typeof(CharacterComposition);

    /// <inheritdoc />
    public IReadOnlyList<CharacterCapabilityKey> RequiredValidatorKeys => _requiredValidators;

    /// <inheritdoc />
    public CharacterCapabilityKey? RequiredContextualValidatorFor(CharacterContentBinding content)
    {
        return _authoredKeys.GetValueOrDefault(content);
    }

    /// <inheritdoc />
    public CharacterCapabilityKey? RequiredOperationEvidenceValidatorFor(CharacterContentBinding content)
    {
        return _authoredKeys.GetValueOrDefault(content);
    }

    /// <inheritdoc />
    public CharacterCapabilityKey? RequiredValidatorFor(CharacterContentBinding content)
    {
        return _authoredKeys.GetValueOrDefault(content);
    }

    /// <inheritdoc />
    public ICharacterComposition Initialize(CharacterContentBinding content)
    {
        RejectRetiredPack(content);
        if (_authoredKeys.ContainsKey(content))
        {
            return new CharacterComposition(new BuildPart("awaiting-choices"),
                BuildFacts.Empty with
                {
                    AuthoredAdvancement = RequiresNumericFeatDecisions(content)
                        ? new AuthoredAdvancementFacts(2, [], [])
                        : AuthoredAdvancementFacts.Empty,
                    FeatAbilityDecisions = RequiresNumericFeatDecisions(content) ? new([]) : null,
                    WeaponAllocations = SupportsWeaponAllocations(content) ? new WeaponAllocationFacts(1, []) : null
                });
        }
        BuildFacts? facts = content.PackId == "srd-5.2.1" && content.PackVersion == "0.2.0"
            ? BuildFacts.Empty
            : null;
        return new CharacterComposition(new BuildPart("awaiting-choices"), facts);
    }

    /// <inheritdoc />
    public void Validate(ICharacterComposition composition)
    {
        if (composition is not CharacterComposition { Build.Stage: "awaiting-choices" } dndComposition)
        {
            throw new InvalidSavedBuildCompositionException("The saved D&D build composition is invalid.");
        }

        dndComposition.Facts?.AuthoredAdvancement?.ValidateStructure();
        if (_authoredKeys.Count == 0 && dndComposition.Facts?.AuthoredAdvancement is not null)
        {
            throw new InvalidSavedBuildCompositionException("Authored advancement has no configured exact binding.");
        }
    }

    /// <inheritdoc />
    public void Validate(CharacterContentBinding content, ICharacterComposition composition)
    {
        RejectRetiredPack(content);
        Validate(composition);
        var dndComposition = (CharacterComposition)composition;
        if (_authoredKeys.ContainsKey(content) != (dndComposition.Facts?.AuthoredAdvancement is not null))
        {
            throw new InvalidSavedBuildCompositionException(
                "Saved authored advancement facts do not match the exact content binding.");
        }
        if (RequiresNumericFeatDecisions(content) != (dndComposition.Facts?.FeatAbilityDecisions is not null))
        {
            throw new InvalidSavedBuildCompositionException(
                "Saved numeric feat decisions do not match the exact content binding.");
        }
        var weaponBinding = SupportsWeaponAllocations(content);
        if (weaponBinding
            ? dndComposition.Facts is not { WeaponId: null, WeaponAllocations: not null }
            : dndComposition.Facts?.WeaponAllocations is not null)
        {
            throw new InvalidSavedBuildCompositionException(
                "Saved weapon allocations do not match the exact content binding.");
        }
    }

    internal bool RequiresNumericFeatDecisions(CharacterContentBinding content)
    {
        return _numericFeatBindings.Contains(content);
    }

    /// <summary>Reports whether the exact host-configured binding owns weapon allocation authority.</summary>
    public bool SupportsWeaponAllocations(CharacterContentBinding content)
    {
        return _weaponAllocationBindings.Contains(content);
    }

    /// <inheritdoc />
    public ICharacterComposition DeserializePersistedComposition(string json)
    {
        var composition = JsonSerializer.Deserialize<CharacterComposition>(json, _persistedCompositionOptions);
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
        options.Converters.Add(new BuildFactsJsonConverter());
        options.Converters.Add(new BuildFactsAbilityGenerationJsonConverter());
        options.Converters.Add(new OptionOverridesJsonConverter());
        return options;
    }

    private static bool IsRetiredPack(CharacterContentBinding content)
    {
        return content.PackId == "srd-5.2.1-f05";
    }

    private static void RejectRetiredPack(CharacterContentBinding content)
    {
        if (IsRetiredPack(content))
        {
            throw new InvalidSavedBuildCompositionException("The retired D&D content pack is unsupported.");
        }
    }
}

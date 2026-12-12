using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using Starlights.RuleSets.DND5E5.Abilities;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Immutable player facts, independent of the recalculable sheet.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BuildFacts
{

    /// <summary>
    /// Copies persisted facts into protected read-only views.
    /// </summary>
    [JsonConstructor]
    public BuildFacts(IReadOnlyDictionary<string, IReadOnlyList<string>> choices,
        IReadOnlyDictionary<string, int> inputs, IReadOnlyList<EquipmentReceipt> receipts,
        string? armorId, string? weaponId, AbilityGeneration? abilityGeneration = null,
        IReadOnlyDictionary<string, bool>? optionOverrides = null, IReadOnlyList<string>? sourceIds = null,
        WeaponAllocationFacts? weaponAllocations = null)
    {
        // Preserve malformed nulls from rehydration so the Ruleset validator can classify them before use.
        Choices = choices is null ? null! : new ReadOnlyDictionary<string, IReadOnlyList<string>>(choices.ToDictionary(
            pair => pair.Key,
            pair => pair.Value is null ? null! : (IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),
            StringComparer.Ordinal));
        Inputs = inputs is null ? null! : new ReadOnlyDictionary<string, int>(
            inputs.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));
        Receipts = receipts is null ? null! : Array.AsReadOnly(receipts.ToArray());
        ArmorId = armorId;
        WeaponId = weaponId;
        AbilityGeneration = abilityGeneration ?? AbilityGeneration.Default;
        OptionOverrides = optionOverrides is ExplicitNullOptionOverrides
            ? null!
            : new ReadOnlyDictionary<string, bool>((optionOverrides ?? new Dictionary<string, bool>())
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));
        SourceIds = sourceIds is null ? null : Array.AsReadOnly(sourceIds.ToArray());
        WeaponAllocations = weaponAllocations is null ? null : new WeaponAllocationFacts(
            weaponAllocations.Version, weaponAllocations.Entries);
    }

    /// <summary>
    /// Gets recorded intent, including decisions whose origin is no longer active.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Choices
    {
        get;
    }

    /// <summary>
    /// Gets player-assigned base ability values.
    /// </summary>
    public IReadOnlyDictionary<string, int> Inputs
    {
        get;
    }

    /// <summary>
    /// Gets independent, irreversible starting-package receipts.
    /// </summary>
    public IReadOnlyList<EquipmentReceipt> Receipts
    {
        get;
    }

    /// <summary>
    /// Gets the owned armor allocation.
    /// </summary>
    public string? ArmorId
    {
        get;
    }

    /// <summary>
    /// Gets the owned weapon allocation.
    /// </summary>
    public string? WeaponId
    {
        get;
    }

    /// <summary>
    /// Gets the generation method and original application dice; absent legacy state means standard array.
    /// </summary>
    public AbilityGeneration AbilityGeneration
    {
        get;
    }

    /// <summary>
    /// Gets explicit player overrides keyed by offered Character Option identity.
    /// </summary>
    public IReadOnlyDictionary<string, bool> OptionOverrides
    {
        get;
    }

    /// <summary>
    /// Gets selected optional Sources; null is reserved for compatible legacy state.
    /// </summary>
    public IReadOnlyList<string>? SourceIds
    {
        get;
    }

    /// <summary>
    /// Gets authored advancement facts when the exact binding supports them.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AuthoredAdvancementFacts? AuthoredAdvancement { get; init; }

    // The pinned Ruleset provider validates this part against the content and owner graph.
    [JsonInclude]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal NumericFeatDecisionFacts? FeatAbilityDecisions { get; init; }

    /// <summary>Gets the exact-pin versioned allocation set; absence denotes an earlier binding.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WeaponAllocationFacts? WeaponAllocations { get; init; }

    /// <summary>
    /// Creates a new uncompleted build.
    /// </summary>
    public static BuildFacts Empty => new(new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<string, int>(), [], null, null);
}

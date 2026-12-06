using System.Collections.ObjectModel;
using Starlights.RuleSets.DND5E5.Abilities;
using Starlights.RuleSets.DND5E5.Building.Migration;

namespace Starlights.RuleSets.DND5E5.Building;

// Non-HP read model shared by real composition evaluation and initial migration.
// It deliberately has no advancement object, gain, baseline or provenance field.
internal sealed class BuildEvaluationIntent
{
    private BuildEvaluationIntent(IReadOnlyDictionary<string, IReadOnlyList<string>> choices,
        IReadOnlyDictionary<string, int> inputs, IReadOnlyList<EquipmentReceipt> receipts,
        string? armorId, string? weaponId, AbilityGeneration generation,
        IReadOnlyDictionary<string, bool> overrides, IReadOnlyList<string> sourceIds)
    {
        Choices = new ReadOnlyDictionary<string, IReadOnlyList<string>>(choices.ToDictionary(
            pair => pair.Key, pair => (IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()), StringComparer.Ordinal));
        Inputs = new ReadOnlyDictionary<string, int>(inputs.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));
        Receipts = Array.AsReadOnly(receipts.ToArray());
        ArmorId = armorId;
        WeaponId = weaponId;
        AbilityGeneration = generation;
        OptionOverrides = new ReadOnlyDictionary<string, bool>(overrides.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));
        SourceIds = Array.AsReadOnly(sourceIds.ToArray());
    }

    internal IReadOnlyDictionary<string, IReadOnlyList<string>> Choices { get; }
    internal IReadOnlyDictionary<string, int> Inputs { get; }
    internal IReadOnlyList<EquipmentReceipt> Receipts { get; }
    internal string? ArmorId { get; }
    internal string? WeaponId { get; }
    internal AbilityGeneration AbilityGeneration { get; }
    internal IReadOnlyDictionary<string, bool> OptionOverrides { get; }
    internal IReadOnlyList<string> SourceIds { get; }

    internal static BuildEvaluationIntent FromCompositionFacts(BuildFacts facts, IReadOnlyList<string> sourceIds)
    {
        facts.Advancement?.ValidateStructure();
        return new(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, sourceIds);
    }

    internal static BuildEvaluationIntent FromPrepared(PreparedFighterMigrationIntent prepared)
    {
        return new(prepared.Choices, prepared.Inputs, prepared.Receipts, prepared.ArmorId, prepared.WeaponId,
            prepared.AbilityGeneration, prepared.OptionOverrides, prepared.SelectedSourceIds);
    }

    internal BuildEvaluationIntent WithChoices(IReadOnlyDictionary<string, IReadOnlyList<string>> choices)
    {
        return new(choices, Inputs, Receipts, ArmorId, WeaponId, AbilityGeneration, OptionOverrides, SourceIds);
    }
}

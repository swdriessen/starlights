using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

// Check the owner-read completion evidence before publishing any F05 calculated results.
internal static class DndCurrentSnapshotGuard
{
    internal static void Validate(CharacterEditState state, BuildFacts facts, BuildView view)
    {
        if (state.Revision < 0 || state.Status is not ("pending" or "ready" or "failed"))
        {
            throw Unavailable();
        }

        if (state.Status != "ready")
        {
            return;
        }

        if (state.Revision > 0)
        {
            if (state.SheetRevision != state.Revision)
            {
                throw Unavailable();
            }

            return;
        }

        var advancement = facts.Advancement;
        var initial = state.OperationId is null && state.SheetRevision is null
            && advancement is { Entries.Count: 0, ClassChoices.Count: 0, HitPointGains.Count: 0 }
            && (advancement.AbilityIncreases is null || advancement.AbilityIncreases.Count == 0)
            && facts.Choices.Count == 0 && facts.Receipts.Count == 0
            && facts.ArmorId is null && facts.WeaponId is null && facts.OptionOverrides.Count == 0
            && facts.AbilityGeneration.Method == "standard-array" && facts.AbilityGeneration.Rolls.Count == 0
            && view.Sources.All(source => source.Selected)
            && view.Abilities.Count == view.AbilityInputOptions.Count
            && facts.Inputs.Count == view.Abilities.Count
            && view.Abilities.Select((ability, index) =>
                    facts.Inputs.TryGetValue(ability.Id, out var input) && input == view.AbilityInputOptions[index])
                .All(match => match);
        if (!initial)
        {
            throw Unavailable();
        }
    }

    private static CharacterCapabilityEditConflictException Unavailable()
    {
        return new("character.calculation-unavailable");
    }
}

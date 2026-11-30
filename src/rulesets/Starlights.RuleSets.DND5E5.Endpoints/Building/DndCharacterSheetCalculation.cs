using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Building;

/// <summary>
/// Calculates the common sheet cache using DND rules and the supplied immutable composition.
/// </summary>
public sealed class DndCharacterSheetCalculation : ICharacterSheetCalculation
{
    /// <inheritdoc />
    public Task<CharacterSheetResponse?> CalculateAsync(ICharacterBuildRules rules, ICharacterComposition composition)
    {
        var dnd = rules as BuildRules
            ?? throw new UnsupportedCharacterBuildException("The selected build policy cannot calculate a DND sheet.");
        var view = dnd.View(composition);
        var facts = BuildRules.Facts(composition);
        if (!DndCharacterBuildSnapshotProjector.CanRepresentRequiredSenses(dnd, view, facts))
        {
            return Task.FromResult<CharacterSheetResponse?>(null);
        }
        var typedSheet = DndCharacterBuildSnapshotProjector.TypedFighterSheet(dnd, composition, view, facts);
        var canCache = facts.Advancement is null
            || view.SheetReady && !DndCharacterBuildSnapshotProjector.HasUnresolvedAdvancement(view, facts, dnd);
        if (typedSheet is not null)
        {
            return Task.FromResult<CharacterSheetResponse?>(typedSheet);
        }

        if (!canCache)
        {
            return Task.FromResult<CharacterSheetResponse?>(null);
        }

        var sheet = DndCharacterBuildSnapshotProjector.Sheet(view, facts) with
        {
            Attacks = DndCharacterBuildSnapshotProjector.GenericAttacks(dnd, composition, view, facts)
        };
        return Task.FromResult<CharacterSheetResponse?>(sheet);
    }
}

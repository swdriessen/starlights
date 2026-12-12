using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Derives bounded capabilities from an interpreted pack; callers must establish trust independently.
/// </summary>
public static class AuthoredContentCapabilities
{
    /// <summary>
    /// Validates the exact root and derives immutable capability flags.
    /// </summary>
    public static (bool NumericFeats, bool WeaponAllocations) Derive(
        ContentPack pack, CharacterContentBinding binding)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(binding);
        if (pack.PackId != binding.PackId || pack.Version != binding.PackVersion)
        {
            throw new InvalidOperationException("The authored content does not match its exact binding.");
        }

        pack.ValidateCharacterRoot(binding.CharacterElementId);
        var weapons = pack.Elements.Values.Any(element =>
            element.Property<WeaponProfileProperty>() is not null
            || element.Property<ItemRoleProperty>()?.Role == "weapon");
        if (weapons)
        {
            pack.ValidateWeaponAllocationContent(binding.CharacterElementId);
        }

        return (pack.Elements.Values.Any(NumericFeatOwnerValidation.Supports), weapons);
    }
}

using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

// Persisted equipment intent is not evidence that an item is currently owned or wearable.
internal static class ArmorEquipmentAuthority
{
    internal static (OwnedItem Item, ArmorProperty Armor)? Resolve(ContentPack pack,
        IReadOnlyList<EquipmentReceipt> receipts, string? armorId)
    {
        if (armorId is null)
        {
            return null;
        }

        var matches = receipts.SelectMany(receipt => receipt.Items)
            .Where(item => item.Id == armorId).Take(2).ToArray();
        return matches is [var item] && item.Quantity > 0
            && pack.Elements.TryGetValue(item.ElementId, out var element)
            && element.Property<ArmorProperty>() is { ArmorClass: >= 1 and <= 30 } armor
                ? (item, armor) : null;
    }
}

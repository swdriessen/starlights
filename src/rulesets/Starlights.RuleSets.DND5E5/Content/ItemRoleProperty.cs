using System.Text.Json;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>Declares the bounded equipment authority assigned to a DND item Element.</summary>
public sealed record ItemRoleProperty(string Role) : IElementProperty
{
    /// <summary>Parses one strict inventory, weapon or worn-armor role declaration.</summary>
    public static ItemRoleProperty Parse(JsonElement raw)
    {
        StrictWeaponDeclaration.Fields(raw, "kind", "role");
        var role = StrictWeaponDeclaration.Text(raw, "role");
        if (StrictWeaponDeclaration.Text(raw, "kind") != "item-role"
            || role is not ("inventory-only" or "weapon" or "worn-armor"))
        {
            throw StrictWeaponDeclaration.Invalid();
        }

        return new(role);
    }
}

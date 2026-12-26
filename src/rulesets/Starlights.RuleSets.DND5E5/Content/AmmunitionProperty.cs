using System.Text.Json;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// Marks an explicitly declared ammunition item; possession and compatibility remain separate.
/// </summary>
public sealed record AmmunitionProperty : IElementProperty
{
    /// <summary>
    /// Parses the marker without accepting undeclared fields.
    /// </summary>
    public static AmmunitionProperty Parse(JsonElement raw)
    {
        StrictWeaponDeclaration.Fields(raw, "kind");
        return StrictWeaponDeclaration.Text(raw, "kind") == "ammunition"
            ? new() : throw StrictWeaponDeclaration.Invalid();
    }
}

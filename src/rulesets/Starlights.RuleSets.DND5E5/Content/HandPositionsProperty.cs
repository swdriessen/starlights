using System.Text.Json;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// Declares the bounded Human hand-position product policy, not an SRD species trait.
/// </summary>
public sealed record HandPositionsProperty(IReadOnlyList<HandPositionsProperty.Position> Positions) : IElementProperty
{
    /// <summary>
    /// Describes a stable wield-permitted hand position and its display label.
    /// </summary>
    public sealed record Position(string Id, string Label);

    /// <summary>
    /// Parses the explicitly authored reference Human hand policy.
    /// </summary>
    public static HandPositionsProperty Parse(JsonElement raw)
    {
        StrictWeaponDeclaration.Fields(raw, "kind", "policy", "positions");
        if (StrictWeaponDeclaration.Text(raw, "kind") != "hand-positions"
            || StrictWeaponDeclaration.Text(raw, "policy") != "reference-human")
        {
            throw StrictWeaponDeclaration.Invalid();
        }

        var positions = StrictWeaponDeclaration.Array(raw, "positions").Select(position =>
        {
            StrictWeaponDeclaration.Fields(position, "id", "label", "uses");
            var uses = StrictWeaponDeclaration.Array(position, "uses");
            if (uses.Length != 1 || uses[0].ValueKind != JsonValueKind.String || uses[0].GetString() != "wield")
            {
                throw StrictWeaponDeclaration.Invalid();
            }

            var id = StrictWeaponDeclaration.Text(position, "id");
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, @"^[a-z][a-z0-9-]*\z"))
            {
                throw StrictWeaponDeclaration.Invalid();
            }

            return new Position(id, StrictWeaponDeclaration.Text(position, "label"));
        }).ToArray();
        if (positions.Length != 2 || positions.Select(position => position.Id).Distinct(StringComparer.Ordinal).Count() != 2)
        {
            throw StrictWeaponDeclaration.Invalid();
        }

        return new(Array.AsReadOnly(positions));
    }
}

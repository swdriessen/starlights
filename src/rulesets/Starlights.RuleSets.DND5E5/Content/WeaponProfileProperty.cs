using System.Text.Json;
using System.Text.RegularExpressions;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// Declares weapon classification independently from its explicit attack uses; it does not execute them.
/// </summary>
public sealed record WeaponProfileProperty(
    string Classification, string TrainingCategory, string Mastery, IReadOnlyList<string> Traits,
    IReadOnlyList<WeaponProfileProperty.Use> Uses) : IElementProperty
{
    /// <summary>
    /// Describes one weapon use and its allowed abilities, hands, range and optional ammunition.
    /// </summary>
    /// <remarks>
    /// Abilities are choices, not a selected ability. A thrown Melee weapon uses the same ability
    /// options as its melee uses; the chosen modifier for an attack also applies to its damage.
    /// This declaration does not fix a choice across separate attacks.
    /// </remarks>
    public sealed record Use(
        string Id, string Label, string Mode, string Delivery, IReadOnlyList<string> Abilities,
        string Damage, string DamageType, int Hands, int? ReachFeet, Range? RangeFeet, string? AmmunitionItemId);

    /// <summary>
    /// Describes normal and long range in feet.
    /// </summary>
    public sealed record Range(int Normal, int Long);

    /// <summary>
    /// Parses a strict, bounded weapon profile.
    /// </summary>
    public static WeaponProfileProperty Parse(JsonElement raw)
    {
        StrictWeaponDeclaration.Fields(raw, "kind", "classification", "trainingCategory", "mastery", "traits", "uses");
        var classification = StrictWeaponDeclaration.Text(raw, "classification");
        var training = StrictWeaponDeclaration.Text(raw, "trainingCategory");
        var mastery = StrictWeaponDeclaration.Text(raw, "mastery");
        if (StrictWeaponDeclaration.Text(raw, "kind") != "weapon-v2"
            || classification is not ("melee" or "ranged")
            || training is not ("simple" or "martial")
            || mastery is not ("Cleave" or "Graze" or "Nick" or "Push" or "Sap" or "Slow" or "Topple" or "Vex"))
        {
            throw StrictWeaponDeclaration.Invalid();
        }

        var traits = StrictWeaponDeclaration.Array(raw, "traits").Select(value =>
            value.ValueKind == JsonValueKind.String
                && value.GetString() is "heavy" or "two-handed" or "thrown" or "versatile" or "ammunition" or "finesse" or "light"
                ? value.GetString()! : throw StrictWeaponDeclaration.Invalid()).ToArray();
        var uses = StrictWeaponDeclaration.Array(raw, "uses").Select(use => ParseUse(use, classification)).ToArray();
        if (uses.Length == 0 || uses.Select(use => use.Id).Distinct(StringComparer.Ordinal).Count() != uses.Length)
        {
            throw StrictWeaponDeclaration.Invalid();
        }
        if (traits.Distinct(StringComparer.Ordinal).Count() != traits.Length
            || traits.Contains("thrown", StringComparer.Ordinal) != uses.Any(use => use.Delivery == "thrown")
            || traits.Contains("ammunition", StringComparer.Ordinal) != uses.Any(use => use.Delivery == "ammunition")
            || (traits.Contains("two-handed", StringComparer.Ordinal) && uses.Any(use => use.Hands != 2))
            || (traits.Contains("two-handed", StringComparer.Ordinal) && traits.Contains("versatile", StringComparer.Ordinal))
            || (traits.Contains("versatile", StringComparer.Ordinal)
                && (!uses.Any(use => use.Mode == "melee" && use.Hands == 1)
                    || !uses.Any(use => use.Mode == "melee" && use.Hands == 2)))
            || (uses.Any(use => use.Hands == 2) && !traits.Contains("two-handed", StringComparer.Ordinal)
                && !traits.Contains("versatile", StringComparer.Ordinal))
            || (!traits.Contains("finesse", StringComparer.Ordinal) && uses.Any(use => use.Abilities.Count > 1))
            || (traits.Contains("finesse", StringComparer.Ordinal) && uses.Any(use =>
                use.Abilities.Count != 2 || !use.Abilities.Contains("strength", StringComparer.Ordinal)
                    || !use.Abilities.Contains("dexterity", StringComparer.Ordinal))))
        {
            throw StrictWeaponDeclaration.Invalid();
        }
        if (classification == "melee" && uses.Any(use => use.Delivery == "thrown"))
        {
            var meleeUses = uses.Where(use => use.Mode == "melee").ToArray();
            if (meleeUses.Length == 0)
            {
                throw StrictWeaponDeclaration.Invalid();
            }

            var meleeAbilities = meleeUses[0].Abilities.ToHashSet(StringComparer.Ordinal);
            if (uses.Any(use => !meleeAbilities.SetEquals(use.Abilities)))
            {
                // There is no authored mapping from a thrown use to a particular melee variant.
                throw StrictWeaponDeclaration.Invalid();
            }
        }

        return new(classification, training, mastery, Array.AsReadOnly(traits), Array.AsReadOnly(uses));
    }

    private static Use ParseUse(JsonElement raw, string classification)
    {
        StrictWeaponDeclaration.Fields(raw, "id", "label", "mode", "delivery", "abilities", "damage",
            "damageType", "hands", "reachFeet", "rangeFeet", "ammunitionItemId");
        var id = StrictWeaponDeclaration.Text(raw, "id");
        var label = StrictWeaponDeclaration.Text(raw, "label");
        var mode = StrictWeaponDeclaration.Text(raw, "mode");
        var delivery = StrictWeaponDeclaration.Text(raw, "delivery");
        var damage = StrictWeaponDeclaration.Text(raw, "damage");
        var damageType = StrictWeaponDeclaration.Text(raw, "damageType");
        var hands = StrictWeaponDeclaration.Integer(raw, "hands");
        var abilities = StrictWeaponDeclaration.Array(raw, "abilities").Select(value =>
            value.ValueKind == JsonValueKind.String && value.GetString() is "strength" or "dexterity"
                ? value.GetString()! : throw StrictWeaponDeclaration.Invalid()).ToArray();
        if (abilities.Length == 0 || abilities.Distinct(StringComparer.Ordinal).Count() != abilities.Length
            || hands is < 1 or > 2 || !Regex.IsMatch(id, @"^[a-z][a-z0-9-]*\z")
            || !Regex.IsMatch(damage, @"^[1-9][0-9]?d(?:4|6|8|10|12)\z")
            || damageType is not ("bludgeoning" or "piercing" or "slashing")
            || (mode, delivery) is not (("melee", "melee") or ("ranged", "thrown") or ("ranged", "ammunition"))
            || (classification == "ranged" && delivery == "melee")
            || (classification == "melee" && delivery == "ammunition"))
        {
            throw StrictWeaponDeclaration.Invalid();
        }

        var hasReach = raw.TryGetProperty("reachFeet", out _);
        var hasRange = raw.TryGetProperty("rangeFeet", out var rangeRaw);
        var hasAmmo = raw.TryGetProperty("ammunitionItemId", out _);
        if (hasReach != (mode == "melee") || hasRange != (mode == "ranged") || hasAmmo != (delivery == "ammunition"))
        {
            throw StrictWeaponDeclaration.Invalid();
        }

        int? reach = hasReach ? StrictWeaponDeclaration.Integer(raw, "reachFeet") : null;
        Range? range = null;
        if (hasRange)
        {
            StrictWeaponDeclaration.Fields(rangeRaw, "normal", "long");
            range = new(StrictWeaponDeclaration.Integer(rangeRaw, "normal"), StrictWeaponDeclaration.Integer(rangeRaw, "long"));
            if (range.Normal <= 0 || range.Long < range.Normal)
            {
                throw StrictWeaponDeclaration.Invalid();
            }
        }
        if (reach is <= 0)
        {
            throw StrictWeaponDeclaration.Invalid();
        }

        return new(id, label, mode, delivery, Array.AsReadOnly(abilities), damage, damageType, hands,
            reach, range, hasAmmo ? StrictWeaponDeclaration.Text(raw, "ammunitionItemId") : null);
    }
}

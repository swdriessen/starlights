using System.Text.Json;
using Starlights.RuleSets.Core.Content.Components;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>Declares simple and/or martial weapon training on a class or feature Element.</summary>
public sealed record WeaponProficiencyProperty(IReadOnlyList<string> Categories) : IElementProperty, IContentElementComponent
{
    /// <summary>Parses one strict named component with distinct, supported categories.</summary>
    public static WeaponProficiencyProperty Parse(JsonElement raw)
    {
        StrictWeaponDeclaration.Fields(raw, "categories");
        var categories = StrictWeaponDeclaration.Array(raw, "categories").Select(value =>
            value.ValueKind == JsonValueKind.String && value.GetString() is "simple" or "martial"
                ? value.GetString()! : throw StrictWeaponDeclaration.Invalid()).ToArray();
        if (categories.Length == 0
            || categories.Distinct(StringComparer.Ordinal).Count() != categories.Length)
        {
            throw StrictWeaponDeclaration.Invalid();
        }

        return new(Array.AsReadOnly(categories));
    }
}

using System.Text.Json;
using Starlights.RuleSets.Core.Content.Components;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>Reads the named DND weapon-training component from a content Element.</summary>
public sealed class WeaponProficiencyComponentReader : IContentElementComponentReader
{
    /// <inheritdoc />
    public string FieldName => "weaponProficiency";

    /// <inheritdoc />
    public IContentElementComponent Read(JsonElement value)
    {
        return WeaponProficiencyProperty.Parse(value);
    }
}

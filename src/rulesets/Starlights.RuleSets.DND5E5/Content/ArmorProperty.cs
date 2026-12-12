namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// Defines an armor-class base and whether it includes the full Dexterity modifier.
/// </summary>
public sealed record ArmorProperty(int ArmorClass, bool AddDexterity = false) : IElementProperty;

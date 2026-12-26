namespace Starlights.RuleSets.DND5E5.Content.Spells;

/// <summary>
/// Describes the authored verbal, somatic and optional material spell components.
/// </summary>
/// <param name="Verbal">Whether the spell declares a verbal component.</param>
/// <param name="Somatic">Whether the spell declares a somatic component.</param>
/// <param name="Material">The optional material description, without cost or consumption interpretation.</param>
public sealed record SpellComponents(bool Verbal, bool Somatic, string? Material);

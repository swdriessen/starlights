using Starlights.RuleSets.Core.Content.Components;

namespace Starlights.RuleSets.DND5E5.Content.Spells;

/// <summary>
/// Carries a parsed spell definition without granting access or executing casting.
/// </summary>
/// <param name="Level">The declared nonnegative spell level.</param>
/// <param name="School">The authored school label.</param>
/// <param name="CastingTime">The authored casting-time text.</param>
/// <param name="Range">The authored range text.</param>
/// <param name="Components">The declared spell components.</param>
public sealed record SpellDefinitionComponent(
    int Level, string School, string CastingTime, string Range, SpellComponents Components)
    : IContentElementComponent, IElementProperty
{
    /// <summary>
    /// Gets the optional authored duration.
    /// </summary>
    public string? Duration { get; init; }

    /// <summary>
    /// Gets whether the spell is declared as a ritual.
    /// </summary>
    public bool Ritual { get; init; }

    /// <summary>
    /// Gets whether the spell declares concentration.
    /// </summary>
    public bool Concentration { get; init; }
}

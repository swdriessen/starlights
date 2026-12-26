using Starlights.RuleSets.Core.Content.Components;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// A declared per-progression Hit Point gain mechanic.
/// </summary>
public sealed record HitPointGainComponent(
    MechanicKey Mechanic, string ScopeKind, string Progression, string Subject,
    string Target, int Die, int Fixed, string Modifier, string Starting)
    : IContentElementComponent, IElementProperty;

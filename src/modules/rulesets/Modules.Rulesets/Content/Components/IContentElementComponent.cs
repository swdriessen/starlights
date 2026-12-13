namespace Starlights.RuleSets.Core.Content.Components;

/// <summary>
/// Marks a composable, optional part of a common content Element.
/// </summary>
/// <remarks>
/// Content components are generic parsed parts attached by registered readers
/// during common pack reading. They are distinct from the D&amp;D 5e5
/// <c>IElementProperty</c> vocabulary, whose typed declarations are
/// interpreted by the owning Ruleset, and from the legacy
/// <c>Modules.Elements</c> database components.
/// </remarks>
public interface IContentElementComponent;

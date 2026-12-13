namespace Starlights.RuleSets.Core.Content.Components;

/// <summary>
/// Carries a finite semantic presentation order for an Element.
/// </summary>
/// <param name="Order">The ascending semantic order.</param>
public sealed record ContentSortingComponent(double Order) : IContentElementComponent;

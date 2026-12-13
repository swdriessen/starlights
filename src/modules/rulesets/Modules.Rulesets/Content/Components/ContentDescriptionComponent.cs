namespace Starlights.RuleSets.Core.Content.Components;

/// <summary>
/// Carries an Element's optional authored description text.
/// </summary>
/// <param name="Text">The authored description.</param>
public sealed record ContentDescriptionComponent(string Text) : IContentElementComponent;

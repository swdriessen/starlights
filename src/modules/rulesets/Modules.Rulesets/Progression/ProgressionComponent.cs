using Starlights.RuleSets.Core.Content.Components;

namespace Starlights.RuleSets.Core.Progression;

/// <summary>
/// A named progression declared on an Element definition.
/// </summary>
/// <param name="Declaration">The bounded progression declaration.</param>
public sealed record ProgressionComponent(ProgressionDeclaration Declaration) : IContentElementComponent;

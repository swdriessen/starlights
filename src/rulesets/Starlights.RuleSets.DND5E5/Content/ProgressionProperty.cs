using Starlights.RuleSets.Core.Progression;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// A Ruleset property wrapping a neutral progression declaration.
/// </summary>
/// <param name="Declaration">The bounded progression.</param>
public sealed record ProgressionProperty(ProgressionDeclaration Declaration) : IElementProperty;

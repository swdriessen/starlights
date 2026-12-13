namespace Starlights.RuleSets.Core.Content;

/// <summary>
/// Interprets a validated shared content document into an owner-specific result.
/// </summary>
/// <typeparam name="TResult">The concrete result type owned by the Ruleset.</typeparam>
public interface IRulesetContentInterpreter<out TResult> : IRulesetContentRegistration
{
    /// <summary>
    /// Interprets the document using this Ruleset's registered declarations.
    /// </summary>
    /// <param name="document">The common validated content document.</param>
    /// <returns>The immutable Ruleset-owned interpretation.</returns>
    TResult Interpret(ContentPackDocument document);
}

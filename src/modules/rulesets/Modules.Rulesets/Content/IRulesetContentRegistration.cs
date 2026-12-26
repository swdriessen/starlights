namespace Starlights.RuleSets.Core.Content;

/// <summary>
/// Identifies a Ruleset that explicitly supports content interpretation.
/// </summary>
public interface IRulesetContentRegistration
{
    /// <summary>
    /// Gets the canonical uppercase Ruleset identifier.
    /// </summary>
    string RulesetId { get; }
}

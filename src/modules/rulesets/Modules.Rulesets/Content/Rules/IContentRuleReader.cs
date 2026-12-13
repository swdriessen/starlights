using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Rules;

/// <summary>
/// Reads one registered Rule kind into its shared typed definition.
/// </summary>
public interface IContentRuleReader
{
    /// <summary>
    /// Gets the exact ordinal kind this reader claims.
    /// </summary>
    string Kind { get; }

    /// <summary>
    /// Parses a Rule declaration without evaluating its mechanics or Requirement.
    /// </summary>
    /// <param name="declaration">The Rule declaration containing the claimed kind.</param>
    /// <returns>The parsed Rule definition.</returns>
    ContentRuleDefinition Read(JsonElement declaration);
}

using System.Text.Json;

namespace Starlights.RuleSets.Core.Content.Rules.Statistic;

/// <summary>
/// Declares a numeric contribution whose target, operation and expression are interpreted by a Ruleset.
/// </summary>
/// <param name="Id">The stable local Rule identity.</param>
/// <param name="Subject">The declared target subject.</param>
/// <param name="Statistic">The exact declared statistic identifier.</param>
/// <param name="Operation">The declared numeric operation.</param>
/// <param name="Value">The invariant numeric literal or unevaluated expression text.</param>
/// <param name="Requirement">The unevaluated Requirement, when present.</param>
public sealed record StatisticRuleDefinition(string Id, string Subject, string Statistic, string Operation,
    string Value, JsonElement? Requirement = null) : ContentRuleDefinition(Id, Requirement)
{
    /// <inheritdoc />
    public override string Kind => "statistic";
}

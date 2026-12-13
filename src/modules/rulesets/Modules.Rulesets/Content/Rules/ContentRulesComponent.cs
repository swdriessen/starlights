using Starlights.RuleSets.Core.Content.Components;

namespace Starlights.RuleSets.Core.Content.Rules;

/// <summary>
/// Carries an ordered collection of structurally parsed Rule definitions.
/// </summary>
/// <param name="Rules">The Rule definitions in declaration order.</param>
public sealed record ContentRulesComponent(IReadOnlyList<ContentRuleDefinition> Rules)
    : IContentElementComponent;

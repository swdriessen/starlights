namespace Starlights.RuleSets.Core.Content;

/// <summary>
/// Resolves explicitly registered Ruleset content owners without dispatch fallback.
/// </summary>
public sealed class RulesetContentRegistry
{
    private readonly Dictionary<string, IRulesetContentRegistration> _registrations =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly IReadOnlyList<string> _rulesetIds;

    /// <summary>
    /// Creates an immutable registry and rejects missing, duplicate or ambiguous owners.
    /// </summary>
    /// <param name="registrations">The explicitly registered content owners.</param>
    public RulesetContentRegistry(IEnumerable<IRulesetContentRegistration> registrations)
    {
        foreach (var registration in registrations)
        {
            var id = registration.RulesetId;
            if (string.IsNullOrWhiteSpace(id) || id != id.ToUpperInvariant()
                || !_registrations.TryAdd(id, registration))
            {
                throw new InvalidOperationException("Ruleset content registration is invalid or ambiguous.");
            }
        }

        _rulesetIds = Array.AsReadOnly(_registrations.Keys.Order(StringComparer.Ordinal).ToArray());
    }

    /// <summary>
    /// Gets the canonical identifiers registered for content interpretation.
    /// </summary>
    public IReadOnlyList<string> RulesetIds => _rulesetIds;

    /// <summary>
    /// Determines whether an identifier has an explicit registration.
    /// </summary>
    /// <param name="rulesetId">The Ruleset identifier to look up.</param>
    public bool Contains(string rulesetId)
    {
        return _registrations.ContainsKey(rulesetId);
    }

    /// <summary>
    /// Resolves the canonical registration for an identifier, matching input casing insensitively.
    /// </summary>
    /// <param name="rulesetId">The Ruleset identifier to resolve.</param>
    /// <returns>The canonical registration.</returns>
    /// <exception cref="InvalidOperationException">No registration exists for the identifier.</exception>
    public IRulesetContentRegistration GetRequired(string rulesetId)
    {
        return _registrations.TryGetValue(rulesetId, out var registration)
            ? registration
            : throw new InvalidOperationException("The selected Ruleset content interpreter is unavailable.");
    }

    /// <summary>
    /// Resolves the registered uppercase identifier for an input value.
    /// </summary>
    /// <param name="rulesetId">The Ruleset identifier to resolve.</param>
    /// <returns>The registered canonical identifier.</returns>
    public string GetRequiredRulesetId(string rulesetId)
    {
        return GetRequired(rulesetId).RulesetId;
    }
}

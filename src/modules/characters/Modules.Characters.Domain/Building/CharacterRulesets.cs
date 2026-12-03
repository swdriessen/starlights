namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>Resolves explicitly registered Rulesets without registration-order precedence.</summary>
public sealed class CharacterRulesets
{
    private readonly Dictionary<string, ICharacterRuleset> _rulesets = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Rejects duplicate identifiers, invalid composition contracts, and missing persisted decoders.</summary>
    public CharacterRulesets(IEnumerable<ICharacterRuleset> rulesets)
    {
        foreach (var ruleset in rulesets)
        {
            if (string.IsNullOrWhiteSpace(ruleset.Id) || ruleset.Id != ruleset.Id.ToUpperInvariant()
                || !typeof(ICharacterComposition).IsAssignableFrom(ruleset.CompositionType)
                || !_rulesets.TryAdd(ruleset.Id, ruleset))
            {
                throw new InvalidOperationException("Ruleset registration is invalid or ambiguous.");
            }

            if (ruleset is not IPersistedCharacterCompositionDecoder)
            {
                throw new InvalidOperationException(
                    "Registered Rulesets must provide a persisted Character composition decoder.");
            }
        }
    }

    /// <summary>
    /// Gets the canonical identifiers registered for Character initialization.
    /// </summary>
    public IReadOnlyCollection<string> RulesetIds => _rulesets.Values.Select(ruleset => ruleset.Id)
        .Order(StringComparer.Ordinal).ToArray();

    /// <summary>Finds a supported selection; no implicit default or fallback is applied.</summary>
    public bool Contains(string id)
    {
        return _rulesets.ContainsKey(id);
    }

    /// <summary>Resolves a required implementation or surfaces missing configuration.</summary>
    public ICharacterRuleset GetRequired(string id)
    {
        return _rulesets.TryGetValue(id, out var ruleset) ? ruleset
                : throw new InvalidOperationException("The selected Ruleset implementation is unavailable.");
    }
}

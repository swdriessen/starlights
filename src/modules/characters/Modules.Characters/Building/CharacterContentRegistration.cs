using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;

namespace Starlights.Modules.Characters.Building;

/// <summary>
/// A closed, typed content-interpreter pairing for Character catalog composition.
/// </summary>
public abstract class CharacterContentRegistration
{
    internal CharacterContentRegistration()
    {
    }

    internal abstract string Validate(IServiceProvider services, RulesetContentRegistry contentRulesets,
        CharacterRulesets characterRulesets);
}

/// <summary>
/// Verifies that a closed typed content interpreter is paired with its Character Ruleset.
/// </summary>
/// <typeparam name="TResult">The concrete Ruleset-owned interpretation result.</typeparam>
public sealed class CharacterContentRegistration<TResult> : CharacterContentRegistration
{
    private readonly IRulesetContentInterpreter<TResult> _interpreter;

    /// <summary>
    /// Requires the identity, typed interpreter and Character initializer to be the same registered Ruleset.
    /// </summary>
    /// <param name="interpreters">The closed typed Ruleset content services.</param>
    /// <param name="contentRulesets">The common content registration registry.</param>
    /// <param name="characterRulesets">The Character composition registry.</param>
    public CharacterContentRegistration(IEnumerable<IRulesetContentInterpreter<TResult>> interpreters,
        RulesetContentRegistry contentRulesets, CharacterRulesets characterRulesets)
    {
        var interpreterRegistrations = interpreters.ToArray();
        if (interpreterRegistrations.Length != 1)
        {
            throw new InvalidOperationException("Exactly one typed content interpreter must be registered for each Character Ruleset.");
        }

        var interpreter = interpreterRegistrations[0];
        var contentRegistration = contentRulesets.GetRequired(interpreter.RulesetId);
        var characterRuleset = characterRulesets.GetRequired(interpreter.RulesetId);
        if (!ReferenceEquals(interpreter, contentRegistration)
            || !string.Equals(interpreter.RulesetId, contentRegistration.RulesetId, StringComparison.Ordinal)
            || !string.Equals(interpreter.RulesetId, characterRuleset.Id, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The typed content interpreter and Character Ruleset registrations do not match.");
        }

        _interpreter = interpreter;
    }

    internal override string Validate(IServiceProvider services, RulesetContentRegistry contentRulesets,
        CharacterRulesets characterRulesets)
    {
        var interpreters = services.GetService(typeof(IEnumerable<IRulesetContentInterpreter<TResult>>))
            as IEnumerable<IRulesetContentInterpreter<TResult>> ?? [];
        var registered = interpreters.ToArray();
        if (registered.Length != 1 || !ReferenceEquals(registered[0], _interpreter)
            || !ReferenceEquals(contentRulesets.GetRequired(_interpreter.RulesetId), _interpreter)
            || !string.Equals(characterRulesets.GetRequired(_interpreter.RulesetId).Id,
                _interpreter.RulesetId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The typed content interpreter and Character Ruleset registrations do not match.");
        }

        return _interpreter.RulesetId;
    }
}

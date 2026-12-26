using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>
/// Resolves exact-binding Ruleset build policies without exposing a specific Ruleset.
/// </summary>
public interface ICharacterBuildPolicyResolver
{
    /// <summary>
    /// Determines whether the binding has a supported build policy.
    /// </summary>
    bool Supports(CharacterContentBinding content);

    /// <summary>
    /// Resolves the build policy for the requested saved Ruleset and exact content binding.
    /// </summary>
    ICharacterBuildRules Required(string rulesetId, CharacterContentBinding content);

    /// <summary>
    /// Resolves the exact policy and validates a persisted composition before use.
    /// </summary>
    ICharacterBuildRules ValidatePinnedState(string rulesetId, CharacterContentBinding content,
        ICharacterComposition composition);
}

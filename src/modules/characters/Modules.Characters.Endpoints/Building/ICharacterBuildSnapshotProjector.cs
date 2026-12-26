using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>
/// Projects the common build response from one owner-scoped state and its exact build policy.
/// </summary>
public interface ICharacterBuildSnapshotProjector
{
    /// <summary>
    /// Projects the supplied snapshot without reading or mutating storage.
    /// </summary>
    CharacterBuildResponse Project(CharacterEditState state, ICharacterBuildRules rules);

    /// <summary>
    /// Summarizes the stages and completion for a composition using its exact build policy.
    /// </summary>
    CharacterBuildSummary Summarize(ICharacterBuildRules rules, ICharacterComposition composition);

    /// <summary>
    /// Determines whether changing the ability generation input requires explicit confirmation.
    /// </summary>
    bool RequiresAbilityReplacementConfirmation(ICharacterBuildRules rules, ICharacterComposition composition,
        string method, bool reroll);
}

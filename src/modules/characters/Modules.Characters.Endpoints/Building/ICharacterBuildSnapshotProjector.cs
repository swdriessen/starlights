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
}

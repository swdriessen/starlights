using Starlights.Modules.Characters.Data;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Combines one owner-scoped Character snapshot with a neutral operation lifecycle result.</summary>
public sealed record CharacterCapabilityOperationResult(
    CharacterEditState State,
    CharacterOperationResult Operation);

using Starlights.Modules.Characters.Domain.Characters;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Signals persisted composition facts positively identified as invalid for DND5E5 building.
/// </summary>
public sealed class InvalidSavedBuildCompositionException(string message) : InvalidCharacterStateException(message)
{
}

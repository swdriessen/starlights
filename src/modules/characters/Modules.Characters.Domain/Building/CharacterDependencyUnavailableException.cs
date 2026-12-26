namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>
/// Indicates that an otherwise selectable Character decision requires unavailable implementation support.
/// </summary>
public sealed class CharacterDependencyUnavailableException : Exception;

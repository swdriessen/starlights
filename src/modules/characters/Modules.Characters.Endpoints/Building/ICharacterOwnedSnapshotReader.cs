using Starlights.Modules.Characters.Data;

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Reads one authoritative snapshot belonging to the authenticated owner.</summary>
public interface ICharacterOwnedSnapshotReader
{
    /// <summary>Returns null when the Character does not exist for the current owner.</summary>
    Task<CharacterEditState?> ReadAsync(Guid characterId, CancellationToken cancellationToken);
}

namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Executes a server-bound capability command through the owned Character edit protocol.</summary>
public interface ICharacterCapabilityEditCoordinator
{
    /// <summary>Returns the current owned snapshot and the original accepted revision, or null if not owned.</summary>
    Task<CharacterCapabilityEditResult?> EditAsync<TCommand>(
        Guid characterId, ICharacterCapabilityEditRequest request, TCommand command,
        CancellationToken cancellationToken);
}

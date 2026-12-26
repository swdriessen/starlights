namespace Starlights.Modules.Characters.Endpoints.Building;

/// <summary>Owner-scoped invalidations; HTTP remains the source of authoritative Character data.</summary>
public interface ICharacterBuildNotifications
{
    /// <summary>
    /// Announces persisted Ruleset-bound creation to the owner's clients.
    /// </summary>
    Task CreatedAsync(Guid ownerId, Guid characterId);

    /// <summary>Invalidates an owner's clients without transmitting private build facts.</summary>
    Task ChangedAsync(Guid ownerId, Guid characterId, long revision, string status);
}

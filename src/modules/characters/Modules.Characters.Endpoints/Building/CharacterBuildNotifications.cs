using Microsoft.AspNetCore.SignalR;

namespace Starlights.Modules.Characters.Endpoints.Building;

internal sealed class CharacterBuildNotifications(IHubContext<CharacterNotificationsHub> hub) : ICharacterBuildNotifications
{
    /// <inheritdoc />
    public Task CreatedAsync(Guid ownerId, Guid characterId)
    {
        return hub.Clients.Group(CharacterNotificationsHub.OwnerGroup(ownerId))
            .SendAsync("CharacterCreated", new { characterId }, CancellationToken.None);
    }

    public Task ChangedAsync(Guid ownerId, Guid characterId, long revision, string status)
    {
        return hub.Clients.Group(CharacterNotificationsHub.OwnerGroup(ownerId)).SendAsync("CharacterChanged",
                new
                {
                    characterId,
                    revision,
                    status
                }, CancellationToken.None);
    }
}

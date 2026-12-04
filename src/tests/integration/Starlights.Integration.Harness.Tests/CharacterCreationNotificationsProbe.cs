using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.Integration.Harness.Tests;

internal sealed class CharacterCreationNotificationsProbe(Func<Guid, Guid, Task> onCreated) : ICharacterBuildNotifications
{
    /// <inheritdoc />
    public Task CreatedAsync(Guid ownerId, Guid characterId)
    {
        return onCreated(ownerId, characterId);
    }

    /// <inheritdoc />
    public Task ChangedAsync(Guid ownerId, Guid characterId, long revision, string status)
    {
        throw new NotSupportedException("This creation-only probe cannot send edit notifications.");
    }
}

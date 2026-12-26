using Starlights.Modules.Characters.Data;
using Starlights.Platform.Hosting;

namespace Starlights.Modules.Characters.Endpoints.Building;

internal sealed class CharacterOwnedSnapshotReader(ICurrentUser user, ICharacterEditStore store)
    : ICharacterOwnedSnapshotReader
{
    public Task<CharacterEditState?> ReadAsync(Guid characterId, CancellationToken cancellationToken)
    {
        var owner = user.UserId ?? throw new InvalidOperationException("Authenticated Character access is required.");
        return store.ReadAsync(characterId, owner, cancellationToken);
    }
}

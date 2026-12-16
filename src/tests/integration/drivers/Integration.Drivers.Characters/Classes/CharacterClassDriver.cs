using Starlights.Integration.Drivers.Characters.Manage;
using Starlights.Integration.Drivers.Characters.Notifications;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.Integration.Drivers.Characters.Classes;

/// <summary>
/// Reads and answers class Selections for an explicit or most recently created Character.
/// </summary>
public sealed class CharacterClassDriver(
    CharacterCreationDriver characters,
    CharacterCreationDriverContext context,
    CharacterNotificationsDriver notifications) : IDriver
{
    private Guid CurrentCharacterId
    {
        get
        {
            if (context.LastCreatedCharacterId is not { } characterId)
            {
                throw new InvalidOperationException("No Character has been created in this driver context.");
            }

            return characterId;
        }
    }

    /// <summary>
    /// Reads the latest created Character's class Selection.
    /// </summary>
    public Task<CharacterSelectionResponse> GetSelection(HttpClient browser)
    {
        return GetSelection(browser, CurrentCharacterId);
    }

    /// <summary>
    /// Reads the specified Character's class Selection.
    /// </summary>
    public async Task<CharacterSelectionResponse> GetSelection(HttpClient browser, Guid characterId)
    {
        return ClassSelection(await characters.GetBuild(browser, characterId));
    }

    /// <summary>
    /// Chooses an eligible class for the latest created Character.
    /// </summary>
    public Task<CharacterBuildResponse> Choose(HttpClient browser, string name)
    {
        return Choose(browser, CurrentCharacterId, name);
    }

    /// <summary>
    /// Chooses an eligible class and observes its accepted revision's ready notification.
    /// </summary>
    public async Task<CharacterBuildResponse> Choose(HttpClient browser, Guid characterId, string name)
    {
        var build = await characters.GetBuild(browser, characterId);
        var selection = ClassSelection(build);
        var options = selection.Options.Where(option => option.Name == name && option.Eligibility.State == "eligible").ToArray();
        if (options.Length != 1)
        {
            throw new InvalidOperationException($"Expected one eligible class option named '{name}', but found {options.Length}.");
        }

        var request = new RecordCharacterChoiceRequest(build.Revision, Guid.NewGuid(), selection.Id, [options[0].Id]);
        await using var events = await notifications.ListenAsync<CharacterChangedNotification>(browser);

        var edited = await characters.RecordChoice(browser, characterId, request);
        if (edited.AcceptedRevision != build.Revision + 1 || edited.Status != "ready")
        {
            throw new InvalidOperationException(
                $"Class choice expected ready revision {build.Revision + 1}, but received " +
                $"accepted revision {edited.AcceptedRevision}, status '{edited.Status}': {edited.Failure}");
        }

        await events.WaitForEventsAsync(notification =>
            notification.CharacterId == characterId &&
            notification.Revision == edited.AcceptedRevision &&
            notification.Status == CharacterChangeStatus.Ready);
        return edited;
    }

    private static CharacterSelectionResponse ClassSelection(CharacterBuildResponse build)
    {
        var selections = build.Selections.Where(selection =>
            selection.StageId == "class" && selection.Id.EndsWith("/class", StringComparison.Ordinal)).ToArray();
        if (selections.Length != 1)
        {
            throw new InvalidOperationException(
                $"Character '{build.CharacterId}' should have one class selection, but found {selections.Length}.");
        }

        return selections[0];
    }
}

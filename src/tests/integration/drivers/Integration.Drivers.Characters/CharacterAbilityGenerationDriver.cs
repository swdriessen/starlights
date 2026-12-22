using System.Net;
using Starlights.Integration.Drivers.Characters.Notifications;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.Integration.Drivers.Characters;

/// <summary>
/// Changes and observes a Character's Ability Generation Method.
/// </summary>
public sealed class CharacterAbilityGenerationDriver(
    CharacterBuildDriver builds,
    CharactersDriverContext context,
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
    /// Switches the most recently created Character to the requested method.
    /// </summary>
    public Task<CharacterBuildResponse> Switch(HttpClient browser, string method)
    {
        return Switch(browser, CurrentCharacterId, method);
    }

    /// <summary>
    /// Switches the specified Character to the requested method, optionally rerolling active application rolls.
    /// </summary>
    public Task<CharacterBuildResponse> Switch(HttpClient browser, Guid characterId, string method, bool reroll)
    {
        return SwitchAsync(browser, characterId, method, reroll);
    }

    /// <summary>
    /// Switches the specified Character to the requested method and returns its completed build.
    /// </summary>
    public Task<CharacterBuildResponse> Switch(HttpClient browser, Guid characterId, string method)
    {
        return SwitchAsync(browser, characterId, method, false);
    }

    /// <summary>
    /// Attempts a method change and returns its HTTP status for rejection scenarios.
    /// </summary>
    public async Task<HttpStatusCode> SwitchRaw(HttpClient browser, string method)
    {
        var characterId = CurrentCharacterId;
        var current = await builds.GetBuild(browser, characterId);
        using var response = await builds.ChangeAbilityGenerationRaw(browser, characterId,
            new(current.Revision, Guid.NewGuid(), method, ConfirmReplacement: true));
        return response.StatusCode;
    }

    /// <summary>
    /// Records explicit Ability Base Scores and returns the completed build.
    /// </summary>
    public async Task<CharacterBuildResponse> AssignAbilityScores(
        HttpClient browser, Guid characterId, Dictionary<string, int> inputs)
    {
        var current = await builds.GetBuild(browser, characterId);
        return await AssignAbilityScoresAndWait(browser, characterId, current, inputs);
    }

    /// <summary>
    /// Prepares an application-generated result on Strength for a deterministic score assertion.
    /// </summary>
    public async Task<CharacterBuildResponse> PrepareStrengthWithApplicationRoll(
        HttpClient browser, Guid characterId, int score)
    {
        var build = await Switch(browser, characterId, "application-rolls");
        for (var attempt = 0; attempt < 32; attempt++)
        {
            if (build.AbilityGeneration.Rolls.Any(roll => roll.Total == score))
            {
                return await AssignRollToStrength(browser, characterId, build, score);
            }

            build = await Switch(browser, characterId, "application-rolls", reroll: true);
        }

        throw new InvalidOperationException(
            $"Application-generated rolls did not include Ability Base Score {score} after 33 attempts.");
    }

    private async Task<CharacterBuildResponse> SwitchAsync(
        HttpClient browser, Guid characterId, string method, bool reroll)
    {
        if (string.IsNullOrWhiteSpace(method))
        {
            throw new ArgumentException("An Ability Generation Method is required.", nameof(method));
        }

        var current = await builds.GetBuild(browser, characterId);
        await using var events = await notifications.ListenAsync<CharacterChangedNotification>(browser);
        var accepted = await builds.ChangeAbilityGeneration(browser, characterId,
            new(current.Revision, Guid.NewGuid(), method, Reroll: reroll, ConfirmReplacement: true));

        if (accepted.AcceptedRevision != current.Revision + 1 || accepted.Status != "ready")
        {
            throw new InvalidOperationException(
                $"Ability Generation Method change expected ready revision {current.Revision + 1}, but received " +
                $"accepted revision {accepted.AcceptedRevision}, status '{accepted.Status}': {accepted.Failure}");
        }

        await events.WaitForEventsAsync(notification =>
            notification.CharacterId == characterId &&
            notification.Revision == accepted.AcceptedRevision &&
            notification.Status == CharacterChangeStatus.Ready);

        var completed = await builds.GetBuild(browser, characterId);
        if (completed.Revision != accepted.AcceptedRevision ||
            completed.Status != "ready" ||
            completed.AbilityGeneration.Method != method)
        {
            throw new InvalidOperationException(
                $"Ability Generation Method change did not complete as '{method}' at revision {accepted.AcceptedRevision}.");
        }

        return completed;
    }

    private async Task<CharacterBuildResponse> AssignRollToStrength(
        HttpClient browser, Guid characterId, CharacterBuildResponse build, int score)
    {
        var strength = build.Abilities.Single(ability => ability.Name == "Strength");
        if (strength.Input != score)
        {
            var source = build.Abilities.FirstOrDefault(ability => ability.Input == score)
                ?? throw new InvalidOperationException(
                    $"Application-generated rolls contain {score}, but no Ability has that assigned result.");
            var inputs = build.Abilities.ToDictionary(ability => ability.Id,
                ability => ability.Input ?? throw new InvalidOperationException(
                    $"Ability '{ability.Name}' has no assigned application-generated result."));
            inputs[strength.Id] = score;
            inputs[source.Id] = strength.Input
                ?? throw new InvalidOperationException("Strength has no assigned application-generated result.");
            build = await AssignAbilityScoresAndWait(browser, characterId, build, inputs);
        }

        if (build.AbilityGeneration.Method != "application-rolls" ||
            !build.AbilityGeneration.Rolls.Any(roll => roll.Total == score) ||
            build.Abilities.Single(ability => ability.Name == "Strength").Input != score)
        {
            throw new InvalidOperationException(
                $"Strength does not use application-generated Ability Base Score {score}.");
        }

        return build;
    }

    private async Task<CharacterBuildResponse> AssignAbilityScoresAndWait(
        HttpClient browser, Guid characterId, CharacterBuildResponse current, Dictionary<string, int> inputs)
    {
        await using var events = await notifications.ListenAsync<CharacterChangedNotification>(browser);
        var accepted = await builds.AssignAbilityScores(browser, characterId,
            new(current.Revision, Guid.NewGuid(), inputs));

        if (accepted.AcceptedRevision != current.Revision + 1 || accepted.Status != "ready")
        {
            throw new InvalidOperationException(
                $"Ability Base Score assignment expected ready revision {current.Revision + 1}, but received " +
                $"accepted revision {accepted.AcceptedRevision}, status '{accepted.Status}': {accepted.Failure}");
        }

        await events.WaitForEventsAsync(notification =>
            notification.CharacterId == characterId &&
            notification.Revision == accepted.AcceptedRevision &&
            notification.Status == CharacterChangeStatus.Ready);

        return await builds.GetBuild(browser, characterId);
    }
}

using System.Net;
using AwesomeAssertions;
using Starlights.Integration.Drivers.Characters;
using Starlights.Integration.Drivers.Characters.Notifications;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.Integration.Acceptance.Tests.StepDefinitions;

[Binding]
public sealed class AbilityScoreSwitchStepDefinitions
{
    private readonly ScenarioSessionContext _sessionContext;
    private readonly CharacterCreationDriver _characters;
    private readonly CharacterBuildDriver _builds;
    private readonly CharacterAbilityGenerationDriver _generation;
    private readonly CharacterNotificationsDriver _notifications;
    private HttpStatusCode? _lastSwitchStatus;

    public AbilityScoreSwitchStepDefinitions(IIntegrationHost host, ScenarioSessionContext sessionContext)
    {
        _sessionContext = sessionContext;
        _characters = host.GetDriver<CharacterCreationDriver>();
        _builds = host.GetDriver<CharacterBuildDriver>();
        _generation = host.GetDriver<CharacterAbilityGenerationDriver>();
        _notifications = host.GetDriver<CharacterNotificationsDriver>();
    }

    [Given(@"^the Character uses standard array$")]
    public Task GivenTheCharacterUsesStandardArrayAsync()
    {
        return GivenTheCharacterUsesAsync("standard array");
    }

    [Given(@"^the Character uses point buy$")]
    public Task GivenTheCharacterUsesPointBuyAsync()
    {
        return GivenTheCharacterUsesAsync("point buy");
    }

    [Given(@"^the Character uses dice rolls$")]
    public async Task GivenTheCharacterUsesDiceRollsAsync()
    {
        var browser = _sessionContext.Client;
        var characterId = await _characters.Create(browser, "Ability score method switch");
        var build = await _generation.Switch(browser, characterId, "application-rolls");

        build.AbilityGeneration.Method.Should().Be("application-rolls", "the Character uses application-generated dice rolls");
    }

    [When(@"^the user switches the Character to standard array$")]
    public Task WhenTheUserSwitchesTheCharacterToStandardArrayAsync()
    {
        return SwitchCharacterAsync("standard array");
    }

    [When(@"^the user switches the Character to point buy$")]
    public Task WhenTheUserSwitchesTheCharacterToPointBuyAsync()
    {
        return SwitchCharacterAsync("point buy");
    }

    [When(@"^the user switches the Character to dice rolls$")]
    public Task WhenTheUserSwitchesTheCharacterToDiceRollsAsync()
    {
        return SwitchCharacterAsync("dice rolls");
    }

    [When(@"^the user selects standard array for the Character$")]
    public Task WhenTheUserSelectsStandardArrayForTheCharacterAsync()
    {
        return SwitchCharacterAsync("standard array");
    }

    [When(@"^the user selects dice rolls for the Character$")]
    public async Task WhenTheUserSelectsDiceRollsForTheCharacterAsync()
    {
        await _generation.Switch(_sessionContext.Client, "application-rolls");
    }

    [When(@"^the user switches the Character to an unknown Ability Generation Method$")]
    public async Task WhenTheUserSwitchesTheCharacterToAnUnknownAbilityGenerationMethodAsync()
    {
        _lastSwitchStatus = await _generation.SwitchRaw(_sessionContext.Client, "unknown");
    }

    [Then(@"^all six Abilities have an Ability Base Score of (\d+)$")]
    public async Task ThenAllSixAbilitiesHaveAnAbilityBaseScoreOfAsync(int score)
    {
        var build = await _builds.GetBuild(_sessionContext.Client);

        build.Abilities.Should().HaveCount(6, "the Character has six Abilities");
        build.Abilities.Should().OnlyContain(
            ability => ability.BaseScore == score,
            $"all six Abilities should have an Ability Base Score of {score}");
    }

    [Then(@"^(.*) has an Ability Base Score of (\d+)$")]
    public async Task ThenAbilityHasAnAbilityBaseScoreOfAsync(string name, int score)
    {
        var build = await _builds.GetBuild(_sessionContext.Client);
        var ability = build.Abilities.Should()
            .ContainSingle(candidate => candidate.Name == name, $"the Character has one {name} Ability")
            .Which;

        ability.BaseScore.Should().Be(score, $"{name} should have an Ability Base Score of {score}");
    }

    [Then(@"^the Character has no dice results$")]
    public async Task ThenTheCharacterHasNoDiceResultsAsync()
    {
        var build = await _builds.GetBuild(_sessionContext.Client);

        build.AbilityGeneration.Rolls.Should().BeEmpty("the selected method has no dice results");
    }

    [Given(@"^(.*) has an Ability Base Score of (\d+)$")]
    public async Task GivenAbilityHasAnAbilityBaseScoreOfAsync(string name, int score)
    {
        var browser = _sessionContext.Client;
        var build = await _builds.GetBuild(browser);
        var ability = build.Abilities.Should()
            .ContainSingle(candidate => candidate.Name == name, $"the Character has one {name} Ability")
            .Which;
        if (ability.BaseScore == score)
        {
            return;
        }

        var source = build.Abilities.SingleOrDefault(candidate => candidate.Input == score)
            ?? throw new InvalidOperationException($"No Ability currently has the required score {score}.");
        var inputs = build.Abilities.ToDictionary(candidate => candidate.Id,
            candidate => candidate.Input
                ?? throw new InvalidOperationException($"Ability '{candidate.Name}' has no assigned base score."));
        inputs[ability.Id] = score;
        inputs[source.Id] = ability.Input
            ?? throw new InvalidOperationException($"Ability '{name}' has no assigned base score.");

        build = await _generation.AssignAbilityScores(browser, build.CharacterId, inputs);
        build.Abilities.Single(candidate => candidate.Name == name).BaseScore
            .Should().Be(score, $"{name} should start with an Ability Base Score of {score}");
    }

    [Given(@"^Strength has an application-generated dice result of (\d+)$")]
    public async Task GivenStrengthHasAnApplicationGeneratedDiceResultOfAsync(int score)
    {
        var build = await _builds.GetBuild(_sessionContext.Client);
        build = await _generation.PrepareStrengthWithApplicationRoll(_sessionContext.Client, build.CharacterId, score);

        AssertStrengthHasApplicationGeneratedDiceResult(build, score);
    }

    [Given(@"^Strength has a \+2 Ability Score increase$")]
    public async Task GivenStrengthHasAPlusTwoAbilityScoreIncreaseAsync()
    {
        var browser = _sessionContext.Client;
        var character = await _builds.GetBuild(browser);
        var background = character.Selections.Single(selection =>
            selection.Options.Any(option => option.Id == "srd521:background:soldier"));
        character = await ChooseOptionAsync(browser, character, background, "srd521:background:soldier");

        var abilityIncreases = character.Selections.Single(selection =>
            selection.Options.Any(option => option.Id == "srd521:soldier-increases:str-dex"));
        character = await ChooseOptionAsync(browser, character, abilityIncreases, "srd521:soldier-increases:str-dex");

        character.Abilities.Single(ability => ability.Name == "Strength").Score
            .Should().Be(17, "the Soldier background increases Strength by 2 from its base score of 15");
    }

    [Then(@"^the Character uses standard array$")]
    public async Task ThenTheCharacterUsesStandardArrayAsync()
    {
        var build = await _builds.GetBuild(_sessionContext.Client);
        build.AbilityGeneration.Method.Should().Be("standard-array", "standard array remains selected");
    }

    [Then(@"^the Character uses dice rolls$")]
    public async Task ThenTheCharacterUsesDiceRollsAsync()
    {
        var build = await _builds.GetBuild(_sessionContext.Client);
        build.AbilityGeneration.Method.Should().Be("application-rolls", "application-generated dice rolls remain selected");
    }

    [Then(@"^the switch is rejected$")]
    public void ThenTheSwitchIsRejected()
    {
        _lastSwitchStatus.Should().Be(HttpStatusCode.BadRequest, "an unknown Ability Generation Method is rejected");
    }

    [Then(@"^Strength has an application-generated dice result of (\d+)$")]
    public async Task ThenStrengthHasAnApplicationGeneratedDiceResultOfAsync(int score)
    {
        var build = await _builds.GetBuild(_sessionContext.Client);
        AssertStrengthHasApplicationGeneratedDiceResult(build, score);
    }

    [Then(@"^Strength has an Effective Ability Score of (\d+)$")]
    public async Task ThenStrengthHasAnEffectiveAbilityScoreOfAsync(int score)
    {
        var build = await _builds.GetBuild(_sessionContext.Client);
        build.Abilities.Single(ability => ability.Name == "Strength").Score
            .Should().Be(score, $"Strength should have an Effective Ability Score of {score}");
    }

    private async Task GivenTheCharacterUsesAsync(string method)
    {
        var browser = _sessionContext.Client;
        var characterId = await _characters.Create(browser, "Ability score method switch");
        var methodId = AbilityGenerationMethodId(method);

        CharacterBuildResponse build;
        if (methodId == "standard-array")
        {
            build = await _builds.GetBuild(browser, characterId);
        }
        else
        {
            build = await _generation.Switch(browser, characterId, methodId);
        }

        build.AbilityGeneration.Method.Should().Be(methodId, $"the Character should use {method}");
    }

    private Task SwitchCharacterAsync(string method)
    {
        return _generation.Switch(_sessionContext.Client, AbilityGenerationMethodId(method));
    }

    private static void AssertStrengthHasApplicationGeneratedDiceResult(CharacterBuildResponse build, int score)
    {
        build.AbilityGeneration.Method.Should().Be("application-rolls", "the Character uses application-generated dice rolls");
        build.AbilityGeneration.Rolls.Should().Contain(roll => roll.Total == score,
            $"the application should have generated a result of {score}");
        build.Abilities.Single(ability => ability.Name == "Strength").Input
            .Should().Be(score, $"Strength should use the application-generated result of {score}");
    }

    private async Task<CharacterBuildResponse> ChooseOptionAsync(
        HttpClient browser, CharacterBuildResponse current, CharacterSelectionResponse selection, string optionId)
    {
        selection.Options.Should().ContainSingle(option => option.Id == optionId && option.Eligibility.State == "eligible",
            $"the {selection.Name} Selection should offer {optionId}");
        await using var events = await _notifications.ListenAsync<CharacterChangedNotification>(browser);

        var accepted = await _builds.RecordChoice(browser, current.CharacterId,
            new(current.Revision, Guid.NewGuid(), selection.Id, [optionId]));
        if (accepted.AcceptedRevision != current.Revision + 1 || accepted.Status != "ready")
        {
            throw new InvalidOperationException(
                $"Choice recording expected ready revision {current.Revision + 1}, but received " +
                $"accepted revision {accepted.AcceptedRevision}, status '{accepted.Status}': {accepted.Failure}");
        }

        await events.WaitForEventsAsync(notification =>
            notification.CharacterId == current.CharacterId &&
            notification.Revision == accepted.AcceptedRevision &&
            notification.Status == CharacterChangeStatus.Ready);

        return await _builds.GetBuild(browser, current.CharacterId);
    }

    private static string AbilityGenerationMethodId(string method)
    {
        return method switch
        {
            "standard array" => "standard-array",
            "point buy" => "point-buy",
            "dice rolls" => "physical-dice",
            _ => throw new ArgumentOutOfRangeException(nameof(method), method, "The Ability Generation Method is unknown.")
        };
    }
}

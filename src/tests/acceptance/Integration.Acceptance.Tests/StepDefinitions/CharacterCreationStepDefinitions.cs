using AwesomeAssertions;
using Starlights.Integration.Drivers.Characters;
using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.Drivers.Rulesets;

namespace Starlights.Integration.Acceptance.Tests.StepDefinitions;

[Binding]
public class CharacterCreationStepDefinitions
{
    private readonly IIntegrationHost _host;
    private readonly ScenarioSessionContext _sessionContext;
    private readonly IdentityDriver _identity;
    private readonly CharacterCreationDriver _characters;
    private readonly CharacterBuildDriver _builds;
    private readonly CharacterNotificationsDriver _notifications;

    public CharacterCreationStepDefinitions(IIntegrationHost host, ScenarioSessionContext sessionContext)
    {
        _host = host;
        _sessionContext = sessionContext;
        _identity = _host.GetDriver<IdentityDriver>();
        _characters = _host.GetDriver<CharacterCreationDriver>();
        _builds = _host.GetDriver<CharacterBuildDriver>();
        _notifications = _host.GetDriver<CharacterNotificationsDriver>();
    }

    [Given(@"the ""([^""]*)"" ruleset exists")]
    public async Task GivenTheRulesetExistsAsync(string ruleset)
    {
        var rulesets = _host.GetDriver<RulesetDriver>();
        var single = await rulesets.GetRulesetByPackName(_sessionContext.Client, ruleset);
        single.Should().NotBeNull($"the ruleset '{ruleset}' should exist");
    }

    [Given(@"the user is authenticated")]
    public async Task GivenTheUserIsAuthenticatedAsync()
    {
        if (_sessionContext.Session is not null)
        {
            throw new InvalidOperationException("The scenario already has a signed-in user.");
        }

        _sessionContext.Session = await _identity.OpenSessionAsync();
        _sessionContext.Events = await _notifications.ListenAsync(_sessionContext.Client);

        // validate that the user is signed in
        _sessionContext.Client.Should().NotBeNull("the user should be signed in and have a valid client");
    }

    [Given(@"the user's character collection is empty")]
    public async Task GivenTheUsersCharacterCollectionIsEmptyAsync()
    {
        var characters = await _characters.GetCharacters(_sessionContext.Client);
        characters.Should().BeEmpty("the user's character collection should be empty");
    }

    [When(@"the user creates a character with the name ""([^""]*)""")]
    public async Task WhenTheUserCreatesACharacterWithTheNameAsync(string name)
    {
        await _characters.Create(_sessionContext.Client, name);
    }

    [Then(@"the user's character collection should include the character ""([^""]*)""")]
    public async Task ThenTheUsersCharacterCollectionShouldIncludeTheCharacterAsync(string name)
    {
        var characters = await _characters.GetCharacters(_sessionContext.Client);
        // assert
        characters.Should().Contain(c => c.Name == name, $"the user's character collection should include the character '{name}'");
    }

    [Given(@"the user's character collection includes a character named ""([^""]*)""")]
    public async Task GivenTheUsersCharacterCollectionIncludesACharacterNamedAsync(string name)
    {
        var characters = await _characters.GetCharacters(_sessionContext.Client);
        if (!characters.Any(character => character.Name == name))
        {
            await _characters.Create(_sessionContext.Client, name);
        }
    }

    [Then(@"the user's character collection should include two characters named ""([^""]*)""")]
    public async Task ThenTheUsersCharacterCollectionShouldIncludeTwoCharactersNamedAsync(string name)
    {
        var characters = await _characters.GetCharacters(_sessionContext.Client);

        characters.Where(character => character.Name == name)
            .Should().HaveCount(2, $"the user's character collection should include two characters named '{name}'");
    }

    [When(@"the user creates a character")]
    public async Task WhenTheUserCreatesACharacterAsync()
    {
        await _characters.Create(_sessionContext.Client, "the name is not relevant");
    }

    [Then(@"the character should have the ""(.*)"" ability score generation method")]
    public async Task ThenTheCharacterShouldHaveTheStandardArrayAbilityScoreGenerationMethodAsync(string method)
    {
        var build = await _builds.GetBuild(_sessionContext.Client);

        build.AbilityGeneration.Method.Should()
            .Be(method, $"the character should have the '{method}' ability score generation method");
    }

    [Then(@"the character should have the following ability scores:")]
    public async Task ThenTheCharacterShouldHaveTheFollowingAbilityScoresAsync(DataTable dataTable)
    {
        var build = await _builds.GetBuild(_sessionContext.Client);

        foreach (var row in dataTable.Rows)
        {
            var ability = row["ability"];
            var baseScore = int.Parse(row["base score"]);

            build.Abilities.Should()
                .ContainSingle(a => a.Name == ability && a.Score == baseScore, $"the character should have {ability} with base score {baseScore}");

        }
    }

    [Then(@"the character should offer a ""([^""]*)"" selection option")]
    public async Task ThenTheCharacterShouldOfferASelectionOptionAsync(string name)
    {
        var build = await _builds.GetBuild(_sessionContext.Client);
        build.Selections.Should()
            .Contain(item => item.Id == build.Content.CharacterElementId + $"/{name.ToLower()}" && item.StageId == "origin",
                $"the character should have a {name} selection in its origin");
    }

    [Then(@"the character should offer ""([^""]*)"" as a species option")]
    public async Task ThenTheCharacterShouldOfferASpeciesOptionAsync(string name)
    {
        var build = await _builds.GetBuild(_sessionContext.Client);
        var selection = build.Selections.Should()
            .ContainSingle(item => item.Id == build.Content.CharacterElementId + "/species" && item.StageId == "origin",
                "the character should have a species selection in its origin")
            .Which;

        selection.Answers.Should().BeEmpty("a new character has not chosen a species");
        selection.Options.Should().ContainSingle(option => option.Name == name && option.Eligibility.State == "eligible",
            $"the species selection should offer {name}");
    }

}

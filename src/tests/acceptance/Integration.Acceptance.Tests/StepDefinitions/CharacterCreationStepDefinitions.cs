using AwesomeAssertions;
using Starlights.Integration.Drivers.Characters.Manage;
using Starlights.Integration.Drivers.Characters.Notifications;
using Starlights.Integration.Drivers.Identity;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;

namespace Starlights.Integration.Acceptance.Tests.StepDefinitions;

[Binding]
public class CharacterCreationStepDefinitions
{
    private readonly IIntegrationHost _host;
    private readonly ScenarioContext _scenarioContext;
    private readonly ScenarioSessionContext _sessionContext;
    private readonly IdentityDriver _identity;
    private readonly CharacterCreationDriver _characters;
    private readonly CharacterNotificationsDriver _notifications;

    public CharacterCreationStepDefinitions(IIntegrationHost host, ScenarioContext scenarioContext, ScenarioSessionContext sessionContext)
    {
        _host = host;
        _scenarioContext = scenarioContext;
        _sessionContext = sessionContext;
        _identity = _host.GetDriver<IdentityDriver>();
        _characters = _host.GetDriver<CharacterCreationDriver>();
        _notifications = _host.GetDriver<CharacterNotificationsDriver>();
    }

    [Given(@"the ""([^""]*)"" ruleset exists")]
    public Task GivenTheRulesetExistsAsync(string ruleset)
    {
        // we only have one at the moment, so we can ignore the ruleset name for now
        ruleset.Should().NotBeNullOrWhiteSpace("a valid ruleset name must be provided");

        // check if 'srd-5.2.1' exists

        // this step is not implemented currently
        return Task.CompletedTask;
    }

    [Given(@"I am authenticated as a user")]
    public async Task GivenIAmAuthenticatedAsAUserAsync()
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
        await _characters.Create(_sessionContext.Client, new CreateCharacterRequest
        {
            Name = name,
            RulesetId = "DND5E5",
            PackId = "srd-5.2.1",
            PackVersion = "0.2.0",
            CharacterElementId = "srd521:character:default"
        });
    }

    [Then(@"the user's character collection should include the character ""([^""]*)""")]
    public async Task ThenTheUsersCharacterCollectionShouldIncludeTheCharacterAsync(string name)
    {
        var characters = await _characters.GetCharacters(_sessionContext.Client);
        // assert
        characters.Should().Contain(c => c.Name == name, $"the user's character collection should include the character '{name}'");
    }
}

using AwesomeAssertions;
using Starlights.Integration.Drivers.Characters.Manage;

namespace Starlights.Integration.Acceptance.Tests.StepDefinitions;

[Binding]
public class CharacterCreationStepDefinitions
{
    private readonly IIntegrationHost _host;
    private readonly ScenarioContext _scenarioContext;
    private readonly CharacterCreationDriver _characters;

    public CharacterCreationStepDefinitions(IIntegrationHost host, ScenarioContext scenarioContext)
    {
        _host = host;
        _scenarioContext = scenarioContext;
        _characters = _host.GetDriver<CharacterCreationDriver>();
    }

    [Given(@"the ""([^""]*)"" ruleset exists")]
    public Task GivenTheRulesetExistsAsync(string ruleset)
    {
        // we only have one at the moment, so we can ignore the ruleset name for now
        ruleset.Should().NotBeNullOrWhiteSpace("a valid ruleset name must be provided");
        // this step is not implemented currently
        return Task.CompletedTask;
    }

    [Given(@"I am authenticated as a user")]
    public static Task GivenIAmAuthenticatedAsAUserAsync()
    {
        // this step is not implemented currently
        return Task.CompletedTask;
    }

    [Given(@"the user's character collection is empty")]
    public Task GivenTheUsersCharacterCollectionIsEmptyAsync()
    {
        //var characters = await _characters.GetCharacters();
        //characters.Should().BeEmpty("the user's character collection should be empty");
        // this step is not implemented currently
        throw new NotImplementedException("This step is not implemented currently");
    }

    [When(@"the user creates a character with the name ""([^""]*)""")]
    public Task WhenTheUserCreatesACharacterWithTheNameAsync(string name)
    {
        //await _characters.CreateCharacterAsync(name);
        // this step is not implemented currently
        throw new NotImplementedException("This step is not implemented currently");
    }

    [Then(@"the user's character collection should include the character ""([^""]*)""")]
    public Task ThenTheUsersCharacterCollectionShouldIncludeTheCharacterAsync(string name)
    {
        //var characters = await _characters.GetCharacters();
        //characters.Should().Contain(c => c.Name == name, $"the user's character collection should include the character '{name}'");
        // this step is not implemented currently
        throw new NotImplementedException("This step is not implemented currently");
    }
}

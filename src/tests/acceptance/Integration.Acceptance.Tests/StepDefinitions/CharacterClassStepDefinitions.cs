using AwesomeAssertions;
using Starlights.Integration.Drivers.Characters.Classes;

namespace Starlights.Integration.Acceptance.Tests.StepDefinitions;

[Binding]
public sealed class CharacterClassStepDefinitions(
    IIntegrationHost host,
    ScenarioSessionContext sessionContext)
{
    private readonly CharacterClassDriver _classes = host.GetDriver<CharacterClassDriver>();

    [Then(@"the character should offer ""([^""]*)"" as a class option")]
    public async Task ThenTheCharacterShouldOfferAClassOption(string name)
    {
        var selection = await _classes.GetSelection(sessionContext.Client);

        selection.Answers.Should().BeEmpty("a new character has not chosen a class");
        selection.Options.Should().ContainSingle(option => option.Name == name && option.Eligibility.State == "eligible",
            $"the class selection should offer {name}");
    }

    [When(@"the user chooses the class ""([^""]*)""")]
    public async Task WhenTheUserChoosesTheClass(string name)
    {
        await _classes.Choose(sessionContext.Client, name);
    }

    [Then(@"reopening the character should show ""([^""]*)"" as the chosen class")]
    public async Task ThenReopeningTheCharacterShouldShowTheChosenClass(string name)
    {
        var selection = await _classes.GetSelection(sessionContext.Client);
        var option = selection.Options.Should().ContainSingle(option => option.Name == name).Which;
        selection.Answers.Should().Equal(option.Id);
        selection.RecordedAnswers.Should().ContainSingle(answer => answer.AnswerId == option.Id && answer.State == "active");
    }
}

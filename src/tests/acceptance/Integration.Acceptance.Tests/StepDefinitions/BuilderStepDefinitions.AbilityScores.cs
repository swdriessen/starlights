using AwesomeAssertions;
using Starlights.Integration.Drivers.Characters;
using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.Drivers.Rulesets;

namespace Starlights.Integration.Acceptance.Tests.StepDefinitions;

public partial class CharacterCreationStepDefinitions
{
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
}

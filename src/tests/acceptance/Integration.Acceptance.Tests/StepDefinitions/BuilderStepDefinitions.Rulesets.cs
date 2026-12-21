using AwesomeAssertions;
using Starlights.Integration.Drivers.Characters;
using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.Drivers.Rulesets;

namespace Starlights.Integration.Acceptance.Tests.StepDefinitions;

public partial class CharacterCreationStepDefinitions
{
    [Given(@"the ""([^""]*)"" Ruleset exists")]
    [Given(@"the ""([^""]*)"" ruleset exists")]
    public async Task GivenTheRulesetExistsAsync(string ruleset)
    {
        var rulesets = _host.GetDriver<RulesetDriver>();
        var single = await rulesets.GetRulesetByPackName(_sessionContext.Client, ruleset);
        single.Should().NotBeNull($"the ruleset '{ruleset}' should exist");
    }
}

using AwesomeAssertions;
using Starlights.Integration.Drivers.CharacterCreation;
using Starlights.Integration.Extensions;

namespace Starlights.Integration.Tests.Characters.Registration;

[TestClass]
[Ignore("Rewrite retirement: exercises Element registrations via CreateLegacyAsync, not Ruleset build composition. - Do not enable without explicit permission.")]
public sealed class GetRegistrationsEndpointTests : IntegrationTestBase
{
    private IntegrationHost _integration = default!;
    private RegistrationDriver _driver = default!;

    [TestInitialize]
    public async Task Initialize()
    {
        _integration = IntegrationHost.CreateDefaultBuilder(this)
            .Build();

        _driver = _integration.GetDriver<RegistrationDriver>();

        await _integration.InitializeElements();
        await _integration.GetDriver<CharacterCreationDriver>().CreateCharacterAsync();
    }

    [TestMethod]
    [Timeout(TestConstants.Timeout, CooperativeCancellation = true)]
    public async Task GetRegistrations_Returns_Hierarchy()
    {
        // Act
        var registrations = await _driver.GetRegistrations();

        // Assert
        registrations.Should().NotBeEmpty();
    }
}

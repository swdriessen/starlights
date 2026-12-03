using AwesomeAssertions;
using Starlights.Integration.Drivers.CharacterCreation;
using Starlights.Integration.Extensions;

namespace Starlights.Integration.Tests.Characters.Manage;

[TestClass]
[Ignore("Rewrite retirement: sends CharacterCreationOptionId to CreateLegacyAsync, not the owner-scoped CharacterBuild flow. - Do not enable without explicit permission.")]
public sealed class CharacterCreationTests : IntegrationTestBase
{
    private IntegrationHost _integration = default!;
    private CharacterCreationDriver _characterCreationDriver = default!;

    [TestInitialize]
    public async Task Initialize()
    {
        _integration = IntegrationHost.CreateDefaultBuilder(this)
            .Build();

        await _integration.InitializeElements();

        _characterCreationDriver = _integration.GetDriver<CharacterCreationDriver>();
    }

    [TestMethod]
    [Timeout(TestConstants.Timeout, CooperativeCancellation = true)]
    public async Task CreateDefaultCharacter()
    {
        // Act
        var id = await _characterCreationDriver.CreateCharacterAsync();

        // Assert
        id.Should().NotBe(Guid.Empty);
    }
}

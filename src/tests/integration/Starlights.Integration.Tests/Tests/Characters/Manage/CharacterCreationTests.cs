using AwesomeAssertions;
using Starlights.Integration.Drivers.Characters.Manage;
using Starlights.Integration.Drivers.Characters.Notifications;
using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;

namespace Starlights.Integration.Tests.Characters.Manage;

[TestClass]
public sealed class NewCharacterCreationTests : NewIntegrationTestBase
{
    protected override void ConfigureIntegrationHost(IntegrationHostBuilder builder)
    {
        builder
            .WithRealAuthentication()
            .WithDriver<IdentityDriver>()
            .WithDriver<CharacterCreationDriver>();
    }

    [TestMethod]
    [Timeout(TestConstants.Timeout, CooperativeCancellation = true)]
    public async Task CreateDefaultCharacter()
    {
        // setup drivers
        var identity = Host.GetDriver<IdentityDriver>();
        var characters = Host.GetDriver<CharacterCreationDriver>();
        var notifications = Host.GetDriver<CharacterNotificationsDriver>();

        // arrange
        await using var session = await identity.OpenSessionAsync();
        await using var events = await notifications.ListenAsync(session.Client);

        // act
        var id = await characters.Create(session.Client, new CreateCharacterRequest
        {
            Name = "Default Character",
            RulesetId = "DND5E5",
            PackId = "srd-5.2.1",
            PackVersion = "0.2.0",
            CharacterElementId = "srd521:character:default"
        });

        await events.WaitForEventsAsync<CharacterCreatedNotification>(e => e.CharacterId == id);
        var character = await characters.GetCharacter(session.Client, id);

        // assert
        character.CharacterId.Should().Be(id);
        character.Name.Should().Be("Default Character");
    }

    [TestMethod]
    [Timeout(TestConstants.Timeout, CooperativeCancellation = true)]
    public async Task GetCharacters_ReturnsEveryPageForTheSignedInOwner()
    {
        // arrange
        var identity = Host.GetDriver<IdentityDriver>();
        var characters = Host.GetDriver<CharacterCreationDriver>();
        var notifications = Host.GetDriver<CharacterNotificationsDriver>();
        await using var owner = await identity.OpenSessionAsync("owner");
        await using var other = await identity.OpenSessionAsync("other");
        await using var ownerEvents = await notifications.ListenAsync(owner.Client);
        await using var otherEvents = await notifications.ListenAsync(other.Client);
        var request = new CreateCharacterRequest
        {
            Name = "Default Character",
            RulesetId = "DND5E5",
            PackId = "srd-5.2.1",
            PackVersion = "0.2.0",
            CharacterElementId = "srd521:character:default"
        };
        var ownerIds = new List<Guid>();
        for (var index = 0; index < 51; index++)
        {
            ownerIds.Add(await characters.Create(owner.Client, request));
        }

        var otherId = await characters.Create(other.Client, request);
        await ownerEvents.WaitForEventsAsync<CharacterCreatedNotification>(e => e.CharacterId == ownerIds[^1]);
        await otherEvents.WaitForEventsAsync<CharacterCreatedNotification>(e => e.CharacterId == otherId);

        // act
        var ownerCharacters = await characters.GetCharacters(owner.Client);
        var otherCharacters = await characters.GetCharacters(other.Client);

        // assert
        ownerCharacters.Select(character => character.CharacterId).Should().BeEquivalentTo(ownerIds);
        otherCharacters.Select(character => character.CharacterId).Should().Equal(otherId);
    }
}

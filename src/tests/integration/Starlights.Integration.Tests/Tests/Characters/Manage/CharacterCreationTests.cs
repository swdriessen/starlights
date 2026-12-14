using AwesomeAssertions;
using Starlights.Integration.Drivers.Characters.Manage;
using Starlights.Integration.Drivers.Characters.Notifications;
using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Endpoints.Characters.CreateCharacter;

namespace Starlights.Integration.Tests.Characters.Manage;

[TestClass]
public sealed class NewCharacterCreationTests
{
    private IntegrationTestEnvironment _environment = default!;
    private IIntegrationHost _integration = default!;

    [TestInitialize]
    public async Task Initialize()
    {
        _environment = new IntegrationTestEnvironment();
        var builder = IntegrationHost.CreateBuilder()
            .WithTestEnvironment(_environment)
            .WithRealAuthentication()
            .RegisterDriverContext<IdentityDriverContext>()
            .WithDriverAssemblies(
                typeof(IdentityDriver).Assembly,
                typeof(CharacterCreationDriver).Assembly)
            .WithTestContext(TestContext);

        await builder.WithIsolatedApplicationStorageAsync(_environment.DataDirectory, TestContext.CancellationToken);
        _integration = builder.Build();
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        if (_integration is IAsyncDisposable asyncDisposable)
        {
            await asyncDisposable.DisposeAsync();
        }

        if (_environment is not null)
        {
            await _environment.DisposeAsync();
        }
    }

    public TestContext TestContext { get; set; } = default!;

    [TestMethod]
    [Timeout(TestConstants.Timeout, CooperativeCancellation = true)]
    public async Task CreateDefaultCharacter()
    {
        // arrange
        var identity = _integration.GetDriver<IdentityDriver>();
        var creation = _integration.GetDriver<CharacterCreationDriver>();
        var notifications = _integration.GetDriver<CharacterNotificationsDriver>();
        await identity.CreateAccount();
        using var owner = await identity.SignIn();
        await using var events = await notifications.ListenAsync<CharacterCreatedNotification>(owner);

        // act
        var id = await creation.Create(owner, new CreateCharacterRequest
        {
            Name = "Default Character",
            RulesetId = "DND5E5",
            PackId = "srd-5.2.1",
            PackVersion = "0.2.0",
            CharacterElementId = "srd521:character:default"
        });

        // assert
        id.Should().NotBe(Guid.Empty);
        var created = await events.WaitForEventsAsync(
            notification => notification.CharacterId == id,
            timeout: TimeSpan.FromSeconds(30));
        created.Should().ContainSingle()
            .Which.CharacterId.Should().Be(id);
    }
}
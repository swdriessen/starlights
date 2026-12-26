using AwesomeAssertions;
using Starlights.Integration.Drivers.Characters;
using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.Extensions;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class CharacterClassDriverTests(TestContext testContext)
{
    private IntegrationTestEnvironment _environment = null!;
    private IntegrationHost _host = null!;

    [TestInitialize]
    public async Task Initialize()
    {
        _environment = new IntegrationTestEnvironment();
        _host = await (await IntegrationHost.CreateBuilder().WithStarlightsApplication()
            .WithTestContext(testContext)
            .WithTestEnvironment(_environment)
            .WithRealAuthentication()
            .WithDriver<IdentityDriver>()
            .WithDriver<CharacterCreationDriver>()
            .WithDriver<CharacterBuildDriver>()
            .WithDriver<CharacterClassDriver>()
            .WithIsolatedApplicationStorageAsync(_environment.DataDirectory, testContext.CancellationToken))
            .BuildAsync(testContext.CancellationToken);
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        try
        {
            if (_host is not null)
            {
                await _host.DisposeAsync();
            }
        }
        finally
        {
            if (_environment is not null)
            {
                await _environment.DisposeAsync();
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CurrentCharacter_MissingId_FailsBeforeSendingARequest(bool choose)
    {
        // arrange
        var classes = _host.GetDriver<CharacterClassDriver>();
        using var browser = new HttpClient(new UnexpectedRequestHandler()) { BaseAddress = new Uri("https://localhost") };

        // act
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () =>
        {
            if (choose)
            {
                await classes.Choose(browser, "Fighter");
            }
            else
            {
                await classes.GetSelection(browser);
            }
        });

        // assert
        Assert.Contains("No Character has been created", exception.Message);
    }

    [TestMethod]
    public async Task Choose_ExplicitId_DoesNotTargetOrReplaceTheLatestCharacter()
    {
        // arrange
        await using var owner = await _host.GetDriver<IdentityDriver>().OpenSessionAsync();
        var characters = _host.GetDriver<CharacterCreationDriver>();
        var classes = _host.GetDriver<CharacterClassDriver>();
        var firstId = await characters.Create(owner.Client, "First");
        var latestId = await characters.Create(owner.Client, "Latest");

        // act
        var edited = await classes.Choose(owner.Client, firstId, "Fighter");
        var first = await classes.GetSelection(owner.Client, firstId);
        var latest = await classes.GetSelection(owner.Client);

        // assert
        Assert.AreEqual(firstId, edited.CharacterId);
        first.Answers.Should().Equal("srd521:class:fighter");
        Assert.IsEmpty(latest.Answers);
        Assert.AreEqual(latestId, _host.GetDriver<CharactersDriverContext>().LastCreatedCharacterId);
    }

    private sealed class UnexpectedRequestHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            throw new AssertFailedException("No HTTP request should be sent without a current Character.");
        }
    }
}

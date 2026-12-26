using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.Extensions;

namespace Starlights.Integration.Identity.Accounts;

[TestClass]
[Ignore("Only E2E tests use Aspire for now.")]
public sealed class AccountBrowserJourneyTests : BrowserIntegrationTestBase
{
    protected override bool UseAspire => true;

    protected override void ConfigureIntegrationHost(IntegrationHostBuilder builder)
    {
        builder.WithStarlightsAspireAppHost().WithDriver<AccountBrowserDriver>().WithAspireBuilder();
    }

    [TestMethod]
    // Cold Aspire container startup and migrations require a longer budget.
    [Timeout(300_000, CooperativeCancellation = true)]
    // The builder startup rebuilds the shared ui-framework output.
    [DoNotParallelize]
    public async Task Registration_ConfirmationAndSignIn_ShareBuilderSession()
    {
        // arrange
        var driver = Host.GetDriver<AccountBrowserDriver>();
        var username = "browser" + Guid.NewGuid().ToString("N");
        var email = username + "@example.test";
        const string password = "Local-browser-example-42!";

        // act
        await driver.RegisterAsync(username, email, password, TestContext.CancellationToken);
        var scrubbed = await driver.ConfirmRegistrationAsync(email, password, TestContext.CancellationToken);
        await driver.SignInAsync(email, password, TestContext.CancellationToken);

        // assert
        Assert.IsTrue(scrubbed, "Confirmation fragment remained in the browser address.");
        Assert.IsTrue(await driver.BuilderShowsSignedInUserAsync(username, TestContext.CancellationToken));
    }

    [TestMethod]
    // Cold Aspire container startup and migrations require a longer budget.
    [Timeout(300_000, CooperativeCancellation = true)]
    // The builder startup rebuilds the shared ui-framework output.
    [DoNotParallelize]
    public async Task Account_RemainsAvailable_WhenBuilderStops()
    {
        // arrange
        var driver = Host.GetDriver<AccountBrowserDriver>();

        // act
        await ((AspireIntegrationHost)Host).StopBuilderAsync(TestContext.CancellationToken);

        // assert
        Assert.IsTrue(await driver.AccountAndApiAvailableAsync(TestContext.CancellationToken));
    }
}

[TestClass]
[Ignore("Only E2E tests use Aspire for now.")]
public sealed class AccountBrowserIndependenceTests : BrowserIntegrationTestBase
{
    protected override bool UseAspire => true;

    protected override void ConfigureIntegrationHost(IntegrationHostBuilder builder)
    {
        builder.WithStarlightsAspireAppHost().WithDriver<AccountBrowserDriver>().WithAspireBuilderStopped();
    }

    [TestMethod]
    // Cold Aspire container startup and migrations require a longer budget.
    [Timeout(300_000, CooperativeCancellation = true)]
    public async Task Account_RemainsAvailable_WithoutStartingBuilder()
    {
        // arrange
        var driver = Host.GetDriver<AccountBrowserDriver>();

        // assert
        Assert.IsTrue(await driver.AccountAndApiAvailableAsync(TestContext.CancellationToken));
    }
}

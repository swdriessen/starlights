using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.Extensions;
using Starlights.Modules.Identity.Accounts;

namespace Starlights.Integration.Identity.Accounts;

/// <summary>
/// Hosts self-service account tests with real authentication, a controlled clock and captured email.
/// </summary>
public abstract class AccountTestBase : NewIntegrationTestBase
{
    protected const string Password = "Only-for-local-tests-42!";
    protected const string OtherPassword = "Another-local-password-43!";
    protected const string Email = "player@example.test";

    private readonly TestClock _clock = new();
    private Action<IServiceCollection> _settings = _ => { };

    protected AccountDriver Accounts => Host.GetDriver<AccountDriver>();

    protected override void ConfigureIntegrationHost(IntegrationHostBuilder builder)
    {
        builder.RegisterDriverContext<IdentityDriverContext>().WithRealAuthentication().WithIntegrationEmailInbox()
            .ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(_clock);
                _settings(services);
            });
    }

    /// <summary>
    /// Restarts the application with different settings and the same stored accounts.
    /// </summary>
    protected async Task RestartWith(Action<IServiceCollection> settings)
    {
        _settings = settings;
        await RestartIntegrationHostAsync();
    }

    protected void AdvanceClock(TimeSpan duration)
    {
        _clock.Advance(duration);
    }

    protected async Task<HttpStatusCode> SessionStatus(HttpClient browser)
    {
        using var response = await browser.GetAsync("/api/identity/session", TestContext.CancellationToken);
        return response.StatusCode;
    }

    protected Task ProvisionAccount(string username)
    {
        return Host.GetDriver<IdentityDriver>().CreateAccount(username, Password);
    }

    protected async Task DisableAccount(string username)
    {
        using var scope = Host.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAccountAdministration>()
            .SetDisabledAsync(username, true, TestContext.CancellationToken);
    }
}

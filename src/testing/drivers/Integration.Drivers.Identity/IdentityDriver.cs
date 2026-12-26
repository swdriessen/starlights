using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Integration.Authentication;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Identity.Features.Session;
using Starlights.Modules.Identity.Features.SignIn;

namespace Starlights.Integration.Drivers.Identity;

/// <summary>
/// Provides account and browser-session operations for integration tests.
/// </summary>
public sealed class IdentityDriver(
    IntegrationHost host,
    IdentityDriverContext context,
    IntegrationTestContext testContext,
    BrowserRequestHandler writes) : IDriver
{
    /// <summary>
    /// Creates an account and remembers its credentials for this test.
    /// </summary>
    public async Task<Guid> CreateAccount(
        string username = IdentityDriverContext.DefaultUsername,
        string password = IdentityDriverContext.DefaultPassword)
    {
        using var scope = host.Services.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountAdministration>();
        var id = await accounts.CreateAsync(username, password, testContext.CancellationToken);
        context.AccountIds.Add(username, id);
        context.Passwords.Add(username, password);
        return id;
    }

    /// <summary>
    /// Opens a signed-in session, creating the account when this driver does not already know it.
    /// </summary>
    public async Task<IdentitySession> OpenSessionAsync(
        string username = IdentityDriverContext.DefaultUsername,
        string password = IdentityDriverContext.DefaultPassword)
    {
        if (!context.AccountIds.TryGetValue(username, out var accountId))
        {
            accountId = await CreateAccount(username, password);
        }

        var client = await SignIn(username);
        return new IdentitySession(username, accountId, client);
    }

    /// <summary>
    /// Signs in with remembered credentials and returns a cookie-aware client owned by the caller.
    /// </summary>
    public async Task<HttpClient> SignIn(string username = IdentityDriverContext.DefaultUsername)
    {
        if (!context.Passwords.TryGetValue(username, out var password))
        {
            throw new InvalidOperationException($"No test credentials are registered for '{username}'.");
        }

        var browser = host.CreateBrowserClient();
        try
        {
            using var response = await writes.PostJson(browser, "/api/identity/sign-in",
                new SignInRequest { Username = username, Password = password });
            response.StatusCode.Should().Be(HttpStatusCode.NoContent,
                await response.Content.ReadAsStringAsync(testContext.CancellationToken));
            await writes.ClearAntiforgeryToken(browser);
            return browser;
        }
        catch
        {
            browser.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Reads the current browser session.
    /// </summary>
    public async Task<SessionResponse> GetSession(HttpClient browser)
    {
        return await browser.GetFromJsonAsync<SessionResponse>(
            "/api/identity/session", testContext.CancellationToken)
            ?? throw new InvalidOperationException("Missing identity session.");
    }
}

using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Identity.Features.Antiforgery;
using Starlights.Modules.Identity.Features.Session;
using Starlights.Modules.Identity.Features.SignIn;

namespace Starlights.Integration.Drivers.Identity;

/// <summary>
/// Provides account and browser-session operations for integration tests.
/// </summary>
public sealed class IdentityDriver(IntegrationHost host, IdentityDriverContext context, TestContext testContext) : IDriver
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
        context.Passwords.Add(username, password);
        return id;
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
        using var response = await Write(browser, "/api/identity/sign-in",
            new SignInRequest { Username = username, Password = password });
        response.StatusCode.Should().Be(HttpStatusCode.NoContent,
            await response.Content.ReadAsStringAsync(testContext.CancellationToken));
        await ClearAntiforgeryToken(browser);
        return browser;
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

    /// <summary>
    /// Clears the cached antiforgery token for one browser.
    /// </summary>
    public async Task ClearAntiforgeryToken(HttpClient browser)
    {
        var state = context.AntiforgeryTokens.GetValue(browser, _ => new AntiforgeryTokenState());
        await state.Gate.WaitAsync(testContext.CancellationToken);
        try
        {
            state.Token = null;
        }
        finally
        {
            state.Gate.Release();
        }
    }

    /// <summary>
    /// Sends a JSON POST with the browser's cached antiforgery token.
    /// </summary>
    public async Task<HttpResponseMessage> Write(HttpClient browser, string path, object body)
    {
        var token = await GetAntiforgeryToken(browser);
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add(token.HeaderName, token.RequestToken);
        return await browser.SendAsync(request, testContext.CancellationToken);
    }

    private async Task<AntiforgeryResponse> GetAntiforgeryToken(HttpClient browser)
    {
        var state = context.AntiforgeryTokens.GetValue(browser, _ => new AntiforgeryTokenState());
        await state.Gate.WaitAsync(testContext.CancellationToken);
        try
        {
            state.Token ??= await browser.GetFromJsonAsync<AntiforgeryResponse>("/api/identity/antiforgery",
                testContext.CancellationToken) ?? throw new InvalidOperationException("Missing antiforgery token.");
            return state.Token;
        }
        finally
        {
            state.Gate.Release();
        }
    }
}

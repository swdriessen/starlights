using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Starlights.Integration.Authentication;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Identity.Data;
using Starlights.Modules.Identity.Email;
using Starlights.Modules.Identity.Features.Session;

namespace Starlights.Integration.Drivers.Identity;

/// <summary>
/// Performs self-service account requests and returns their unvalidated results.
/// Requires <see cref="EmailInboxExtensions.WithIntegrationEmailInbox"/> to read messages.
/// </summary>
public sealed class AccountDriver(
    IntegrationHost host, BrowserRequestHandler writes, IntegrationTestContext testContext) : IDriver
{
    /// <summary>
    /// Requests a new account.
    /// </summary>
    public Task<AccountResponse> Register(HttpClient browser, string username, string email, string password)
    {
        return Post(browser, "register", new { username, email, password });
    }

    /// <summary>
    /// Creates an anonymous browser client for account API requests.
    /// </summary>
    public HttpClient CreateBrowserClient()
    {
        return host.CreateBrowserClient();
    }

    /// <summary>
    /// Enables or disables public registration for this isolated host.
    /// </summary>
    public void SetPublicRegistrationEnabled(bool enabled)
    {
        host.Services.GetRequiredService<IOptions<RegistrationOptions>>().Value.Enabled = enabled;
    }

    /// <summary>
    /// Reads the number of persisted accounts in this isolated host.
    /// </summary>
    public async Task<int> ReadAccountCount()
    {
        using var scope = host.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IdentityContext>().Users
            .CountAsync(testContext.CancellationToken);
    }

    /// <summary>
    /// Reads an account's persisted registration state and optionally checks its password.
    /// </summary>
    public async Task<AccountSnapshot?> ReadAccount(string username, string? password = null)
    {
        using var scope = host.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByNameAsync(username);
        if (user is null)
        {
            return null;
        }

        bool? passwordMatches = password is null ? null : await users.CheckPasswordAsync(user, password);
        return new AccountSnapshot(
            user.UserName ?? throw new InvalidOperationException($"Account '{username}' has no username."),
            user.Email,
            user.EmailConfirmed,
            user.IsPendingRegistration,
            user.IsDisabled,
            passwordMatches);
    }

    /// <summary>
    /// Disables an existing account through the operator administration contract.
    /// </summary>
    public async Task SetAccountDisabled(string username, bool disabled)
    {
        using var scope = host.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAccountAdministration>()
            .SetDisabledAsync(username, disabled, testContext.CancellationToken);
    }

    /// <summary>
    /// Replaces the confirmation code in a captured email link.
    /// </summary>
    public ReceivedEmail ReplaceConfirmationCode(ReceivedEmail email, string confirmationCode)
    {
        var existingCode = email.FromLink("token");
        return email with { Body = email.Body.Replace(existingCode, confirmationCode, StringComparison.Ordinal) };
    }

    /// <summary>
    /// Submits an emailed confirmation with the registration password.
    /// </summary>
    public Task<AccountResponse> ConfirmEmail(HttpClient browser, ReceivedEmail email, string password)
    {
        return Post(browser, "confirm-email", new { userId = email.FromLink("userId"), token = email.FromLink("token"), password });
    }

    /// <summary>
    /// Requests another confirmation link.
    /// </summary>
    public Task<AccountResponse> ResendConfirmation(HttpClient browser, string email)
    {
        return Post(browser, "resend-confirmation", new { email });
    }

    /// <summary>
    /// Requests a password reset link.
    /// </summary>
    public Task<AccountResponse> ForgotPassword(HttpClient browser, string email)
    {
        return Post(browser, "forgot-password", new { email });
    }

    /// <summary>
    /// Submits an emailed reset with a new password.
    /// </summary>
    public Task<AccountResponse> ResetPassword(HttpClient browser, ReceivedEmail email, string newPassword)
    {
        return Post(browser, "reset-password", new { userId = email.FromLink("userId"), token = email.FromLink("token"), newPassword });
    }

    /// <summary>
    /// Changes the signed-in account's password.
    /// </summary>
    public Task<AccountResponse> ChangePassword(HttpClient browser, string currentPassword, string newPassword)
    {
        return Post(browser, "change-password", new { currentPassword, newPassword });
    }

    /// <summary>
    /// Requests a new address for the signed-in account.
    /// </summary>
    public Task<AccountResponse> ChangeEmail(HttpClient browser, string newEmail, string password)
    {
        return Post(browser, "change-email", new { newEmail, password });
    }

    /// <summary>
    /// Submits an emailed address change.
    /// </summary>
    public Task<AccountResponse> ConfirmEmailChange(HttpClient browser, ReceivedEmail email)
    {
        return Post(browser, "confirm-email-change", new
        {
            userId = email.FromLink("userId"),
            newEmail = email.FromLink("email"),
            token = email.FromLink("token")
        });
    }

    /// <summary>
    /// Signs in with a username or email address.
    /// </summary>
    public async Task<AccountResponse> SignIn(HttpClient browser, string identifier, string password)
    {
        var result = await Post(browser, "sign-in", new { username = identifier, password });
        if (result.Status == HttpStatusCode.NoContent)
        {
            await writes.ClearAntiforgeryToken(browser);
        }

        return result;
    }

    /// <summary>
    /// Reads the current session, returning null when the browser is signed out.
    /// </summary>
    public async Task<SessionResponse?> ReadSession(HttpClient browser)
    {
        using var response = await browser.GetAsync("/api/identity/session", testContext.CancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<SessionResponse>(testContext.CancellationToken)
            ?? throw new InvalidOperationException("The identity session response was empty.");
    }

    /// <summary>
    /// Registers and confirms an account.
    /// </summary>
    public async Task CreateConfirmedAccount(HttpClient browser, string username, string email, string password)
    {
        Require(await Register(browser, username, email, password), HttpStatusCode.Accepted);
        Require(await ConfirmEmail(browser, await LatestEmail(email), password), HttpStatusCode.NoContent);
    }

    /// <summary>
    /// Reads every captured message after background delivery has caught up.
    /// </summary>
    public Task<IReadOnlyList<ReceivedEmail>> ReadInbox()
    {
        return host.Services.GetRequiredService<IntegrationEmailService>()
            .ReadAsync(host.Services.GetRequiredService<IEmailQueue>(), testContext.CancellationToken);
    }

    /// <summary>
    /// Reads the latest message captured for an address.
    /// </summary>
    public async Task<ReceivedEmail> LatestEmail(string recipient)
    {
        return (await ReadInbox()).LastOrDefault(email => email.Recipient == recipient)
            ?? throw new InvalidOperationException($"No message was captured for '{recipient}'.");
    }

    private async Task<AccountResponse> Post(HttpClient browser, string operation, object body)
    {
        using var response = await writes.PostJson(browser, $"/api/identity/{operation}", body);
        return new AccountResponse(response.StatusCode, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
    }

    private static void Require(AccountResponse response, HttpStatusCode expected)
    {
        if (response.Status != expected)
        {
            throw new InvalidOperationException($"Expected {expected} but received {response.Status}: {response.Body}");
        }
    }
}

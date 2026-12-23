using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Integration.Authentication;
using Starlights.Modules.Identity.Email;

namespace Starlights.Integration.Drivers.Identity;

/// <summary>
/// Performs self-service account requests and returns their unvalidated results.
/// Requires <see cref="EmailInboxExtensions.WithEmailInbox"/> to read messages.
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
        return host.Services.GetRequiredService<EmailInbox>()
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

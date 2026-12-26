using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Starlights.Integration.E2E.Tests.Hosting;
using Starlights.Integration.E2E.Tests.Pages;
using Starlights.Integration.Extensions;

namespace Starlights.Integration.E2E.Tests;

/// <summary>
/// Exercises registration, sign-in and account changes through the account app.
/// </summary>
[TestClass]
public sealed class AccountJourneyTests : BrowserIntegrationTestBase
{
    protected override bool UseAspire => true;

    protected override void ConfigureIntegrationHost(IntegrationHostBuilder builder)
    {
        builder.WithAspireBuilder()
            .WithDriverAssemblies(typeof(AccountJourneyTests).Assembly);
    }

    [TestMethod]
    [Timeout(TestConstants.ExtendedTimeout, CooperativeCancellation = true)]
    [DoNotParallelize]
    public async Task Registration_ConfirmationAndSignIn_OpenBuilderSession()
    {
        // arrange
        await using var browser = await E2EHost.CreateBuilder(TestContext)
            .WithIntegrationHost(Host)
            .WithVideo($"{TestContext.TestName}.webm")
            .WithSlowMo(500)
            .BuildAsync(TestContext.CancellationToken);
        var endpoints = Host.Services.GetRequiredService<AspireBrowserEndpoints>();
        using var inbox = new HttpClient { BaseAddress = endpoints.Mailpit };
        var account = browser.GetPage<AccountPage>();
        var username = "browser" + Guid.NewGuid().ToString("N");
        var email = username + "@example.test";
        var newEmail = "changed-" + email;
        const string password = "Local-browser-example-42!";
        const string newPassword = "Updated-browser-example-42!";

        // act
        await account.RegisterAsync(username, email, password);
        var link = await ReadConfirmationLinkAsync(
            inbox, browser.Address, email, "/account/confirm-email", TestContext.CancellationToken);
        await account.OpenConfirmationAsync(link);
        var fragment = new Uri(browser.Page.Url).Fragment;
        await account.ConfirmAsync(password);
        await account.SignInAsync(email, password);

        // assert
        Assert.AreEqual(string.Empty, fragment, "Confirmation fragment remained in the browser address.");
        await browser.Page.GetByText($"Signed in as {username}", new() { Exact = true }).WaitForAsync();

        await browser.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await browser.TakeScreenshotAsync($"{TestContext.TestName}_builder-loaded.png");

        // act - change password
        await account.OpenSettingsAsync();
        await account.ChangePasswordAsync(password, newPassword);
        await account.OpenSettingsAsync();
        await account.SignOutAsync();
        await account.SignInAsync(email, newPassword);
        await browser.Page.GetByText($"Signed in as {username}", new() { Exact = true }).WaitForAsync();
        await browser.TakeScreenshotAsync($"{TestContext.TestName}_change-password.png");

        // act - change email
        await account.OpenSettingsAsync();
        await account.RequestEmailChangeAsync(newEmail, newPassword);
        var changeLink = await ReadConfirmationLinkAsync(
            inbox, browser.Address, newEmail, "/account/confirm-email-change", TestContext.CancellationToken);
        await account.ConfirmEmailChangeAsync(changeLink);
        await account.SignInAsync(newEmail, newPassword);
        await browser.TakeScreenshotAsync($"{TestContext.TestName}_change-email.png");

        // assert - changed credentials
        await browser.Page.GetByText($"Signed in as {username}", new() { Exact = true }).WaitForAsync();
        await browser.TakeScreenshotAsync($"{TestContext.TestName}_changed-credentials.png");
    }

    private static async Task<Uri> ReadConfirmationLinkAsync(
        HttpClient inbox, Uri gateway, string email, string path, CancellationToken cancellationToken)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            var search = await inbox.GetFromJsonAsync<JsonElement>(
                $"/api/v1/search?query={Uri.EscapeDataString($"to:{email}")}", budget.Token);
            foreach (var item in search.GetProperty("messages").EnumerateArray())
            {
                var message = await inbox.GetFromJsonAsync<JsonElement>(
                    $"/api/v1/message/{item.GetProperty("ID").GetString()}", budget.Token);
                var text = message.GetProperty("Text").GetString() ?? string.Empty;
                var match = Regex.Match(text, @"https?://\S+");
                if (match.Success && Uri.TryCreate(match.Value, UriKind.Absolute, out var link)
                    && link.GetLeftPart(UriPartial.Authority) == gateway.GetLeftPart(UriPartial.Authority)
                    && link.AbsolutePath == path)
                {
                    return link;
                }
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), budget.Token);
        }
    }
}

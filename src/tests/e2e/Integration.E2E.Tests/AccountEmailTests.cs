using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Starlights.Integration.E2E.Tests.Hosting;

namespace Starlights.Integration.E2E.Tests;

/// <summary>
/// Verifies account email through the orchestrated application, Mailpit and SQL Server.
/// </summary>
// Starting the builder rebuilds the UI package in this checkout, which breaks another application loading it.
[TestClass]
[Ignore("Temporarily disabled while existing E2E tests are reworked for the account gateway.")]
[DoNotParallelize]
public sealed class AccountEmailTests(TestContext testContext)
{
    private const string _password = "Only-for-local-tests-42!";
    private static readonly TimeSpan _deliveryBudget = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Follows emailed links to confirm a registration and then change its address.
    /// </summary>
    [TestMethod]
    // Cold container startup and migrations dominate this budget.
    [Timeout(300_000, CooperativeCancellation = true)]
    public async Task EmailedLinks_ConfirmARegistrationAndAnAddressChange()
    {
        // arrange
        await using var application = await E2EApplication.StartAsync(
            "app-character-builder", null, ["mailpit"], enableDashboard: false, testContext.CancellationToken);
        using var browser = new HttpClient(new LocalBrowserHandler()) { BaseAddress = application.Address };
        using var inbox = new HttpClient { BaseAddress = application.GetEndpoint("mailpit") };

        // act - register and confirm
        await Post(browser, "register", new { username = "player", email = "player@example.test", password = _password }, HttpStatusCode.Accepted);
        var registration = await ReadLink(inbox, "player@example.test");
        await Post(browser, "confirm-email", new { userId = registration["userId"], token = registration["token"], password = _password }, HttpStatusCode.NoContent);
        await Post(browser, "sign-in", new { username = "player@example.test", password = _password }, HttpStatusCode.NoContent);

        // act - change the address
        await Post(browser, "change-email", new { newEmail = "new@example.test", password = _password }, HttpStatusCode.Accepted);
        var change = await ReadLink(inbox, "new@example.test");
        await Post(browser, "confirm-email-change", new { userId = change["userId"], newEmail = change["email"], token = change["token"] }, HttpStatusCode.NoContent);

        // assert
        Assert.AreEqual(application.Address.Authority, new Uri(registration["link"]).Authority);
        using var visitor = new HttpClient(new LocalBrowserHandler()) { BaseAddress = application.Address };
        await Post(visitor, "sign-in", new { username = "new@example.test", password = _password }, HttpStatusCode.NoContent);
    }

    private async Task Post(HttpClient browser, string operation, object body, HttpStatusCode expected)
    {
        var antiforgery = await browser.GetFromJsonAsync<JsonElement>("/api/identity/antiforgery", testContext.CancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/identity/{operation}") { Content = JsonContent.Create(body) };
        request.Headers.Add(antiforgery.GetProperty("headerName").GetString()!, antiforgery.GetProperty("requestToken").GetString());
        using var response = await browser.SendAsync(request, testContext.CancellationToken);
        Assert.AreEqual(expected, response.StatusCode, await response.Content.ReadAsStringAsync(testContext.CancellationToken));
    }

    private async Task<Dictionary<string, string>> ReadLink(HttpClient inbox, string recipient)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(testContext.CancellationToken);
        budget.CancelAfter(_deliveryBudget);
        while (true)
        {
            var search = await inbox.GetFromJsonAsync<JsonElement>(
                $"/api/v1/search?query={Uri.EscapeDataString($"to:{recipient}")}", budget.Token);
            var messages = search.GetProperty("messages");
            if (messages.GetArrayLength() > 0)
            {
                var message = await inbox.GetFromJsonAsync<JsonElement>(
                    $"/api/v1/message/{messages[0].GetProperty("ID").GetString()}", budget.Token);
                return ParseLink(message.GetProperty("Text").GetString()!);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), budget.Token);
        }
    }

    private static Dictionary<string, string> ParseLink(string text)
    {
        var link = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Single(word => word.Contains("://", StringComparison.Ordinal));
        var values = new Uri(link).Fragment.TrimStart('#').Split('&')
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]));
        values["link"] = link;
        return values;
    }
}

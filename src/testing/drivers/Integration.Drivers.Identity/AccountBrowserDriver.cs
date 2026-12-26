using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace Starlights.Integration.Drivers.Identity;

/// <summary>Exercises account pages and the isolated Mailpit inbox in a browser.</summary>
public sealed class AccountBrowserDriver(AspireBrowserEndpoints endpoints) : IDriver, IAsyncDisposable
{
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private IBrowserContext? _context;
    private IPage? _page;
    private readonly HttpClient _mailpit = new() { BaseAddress = endpoints.Mailpit };

    private async Task<IPage> PageAsync(CancellationToken cancellationToken)
    {
        if (_page is not null)
        {
            return _page;
        }
        _playwright = await Playwright.CreateAsync().WaitAsync(cancellationToken);
        _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true }).WaitAsync(cancellationToken);
        _context = await _browser.NewContextAsync().WaitAsync(cancellationToken);
        _page = await _context.NewPageAsync().WaitAsync(cancellationToken);
        return _page;
    }

    /// <summary>Registers a new account through the account page.</summary>
    public async Task RegisterAsync(string username, string email, string password, CancellationToken cancellationToken)
    {
        var page = await PageAsync(cancellationToken);
        await page.GotoAsync(new Uri(endpoints.Gateway, "/account/register").ToString()).WaitAsync(cancellationToken);
        await page.GetByLabel("Username", new PageGetByLabelOptions { Exact = true }).FillAsync(username);
        await page.GetByLabel("Email address").FillAsync(email);
        await page.GetByLabel("Password").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Register" }).ClickAsync();
        await page.GetByRole(AriaRole.Status).WaitForAsync().WaitAsync(cancellationToken);
    }

    /// <summary>Opens the emailed confirmation link and submits the registration password.</summary>
    public async Task<bool> ConfirmRegistrationAsync(string email, string password, CancellationToken cancellationToken)
    {
        var page = await PageAsync(cancellationToken);
        var link = await ReadConfirmationLinkAsync(email, cancellationToken);
        await page.GotoAsync(link.ToString()).WaitAsync(cancellationToken);
        await page.GetByLabel("Password").WaitForAsync().WaitAsync(cancellationToken);
        var scrubbed = string.IsNullOrEmpty(new Uri(page.Url).Fragment);
        await page.GetByLabel("Password").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Confirm email" }).ClickAsync();
        await page.GetByText("Email confirmed. Please sign in.").WaitForAsync().WaitAsync(cancellationToken);
        return scrubbed;
    }

    /// <summary>Signs in through the account page.</summary>
    public async Task SignInAsync(string username, string password, CancellationToken cancellationToken)
    {
        var page = await PageAsync(cancellationToken);
        await page.GetByLabel("Username or email").FillAsync(username);
        await page.GetByLabel("Password").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Sign in", Exact = true }).ClickAsync();
        await page.WaitForURLAsync("**/builder/**").WaitAsync(cancellationToken);
    }

    /// <summary>Checks the builder's authenticated account indicator.</summary>
    public async Task<bool> BuilderShowsSignedInUserAsync(string username, CancellationToken cancellationToken)
    {
        var page = await PageAsync(cancellationToken);
        var indicator = page.GetByText($"Signed in as {username}", new PageGetByTextOptions { Exact = true });
        await indicator.WaitForAsync().WaitAsync(cancellationToken);
        return await indicator.IsVisibleAsync();
    }

    /// <summary>Checks the account page and antiforgery API through the gateway.</summary>
    public async Task<bool> AccountAndApiAvailableAsync(CancellationToken cancellationToken)
    {
        var page = await PageAsync(cancellationToken);
        var response = await page.GotoAsync(new Uri(endpoints.Gateway, "/account/sign-in").ToString()).WaitAsync(cancellationToken);
        using var client = new HttpClient { BaseAddress = endpoints.Gateway };
        using var antiforgery = await client.GetAsync("/api/identity/antiforgery", cancellationToken);
        return response?.Status == (int)HttpStatusCode.OK && antiforgery.IsSuccessStatusCode
            && await page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Sign in" }).IsVisibleAsync();
    }

    private async Task<Uri> ReadConfirmationLinkAsync(string email, CancellationToken cancellationToken)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            var search = await _mailpit.GetFromJsonAsync<JsonElement>(
                $"/api/v1/search?query={Uri.EscapeDataString($"to:{email}")}", budget.Token);
            foreach (var item in search.GetProperty("messages").EnumerateArray())
            {
                var message = await _mailpit.GetFromJsonAsync<JsonElement>(
                    $"/api/v1/message/{item.GetProperty("ID").GetString()}", budget.Token);
                var text = message.GetProperty("Text").GetString() ?? "";
                var match = Regex.Match(text, @"https?://\S+");
                if (match.Success && Uri.TryCreate(match.Value, UriKind.Absolute, out var link)
                    && link.GetLeftPart(UriPartial.Authority) == endpoints.Gateway.GetLeftPart(UriPartial.Authority)
                    && link.AbsolutePath == "/account/confirm-email")
                {
                    return link;
                }
            }
            await Task.Delay(TimeSpan.FromMilliseconds(250), budget.Token);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_context is not null)
            {
                await _context.CloseAsync();
            }
            if (_browser is not null)
            {
                await _browser.CloseAsync();
            }
        }
        finally
        {
            _playwright?.Dispose();
            _mailpit.Dispose();
        }
    }
}

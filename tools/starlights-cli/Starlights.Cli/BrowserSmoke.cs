using Microsoft.Playwright;

namespace Starlights.Cli;

internal static class BrowserSmoke
{
    private static ILocator Button(IPage page, string name)
    {
        return page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });
    }

    internal static async Task ProvisionDemoAsync(IBrowser browser, string dashboardUrl, string password, string? videoPath)
    {
        await using var recording = await BrowserRecording.StartAsync(browser, videoPath, ignoreHttpsErrors: true);
        var page = recording.Page;
        page.SetDefaultTimeout(30_000);
        Console.Error.WriteLine("Setting the session-only demo password in the dashboard.");
        await page.GotoAsync(dashboardUrl);
        await page.GetByRole(AriaRole.Link, new() { Name = "verification-demo-password", Exact = true }).ClickAsync();
        var value = page.GetByRole(AriaRole.Region, new() { Name = "Value", Exact = true });
        await value.Locator("input[type=password]").FillAsync(password);
        await value.GetByRole(AriaRole.Checkbox, new() { Name = "Save to user secrets" }).UncheckAsync();
        await value.GetByRole(AriaRole.Button, new() { Name = "Set parameter", Exact = true }).ClickAsync();
        await value.GetByRole(AriaRole.Button, new() { Name = "Delete value", Exact = true }).WaitForAsync();

        Console.Error.WriteLine("Creating the demo account through the backend dashboard command.");
        await page.GetByRole(AriaRole.Link, new() { Name = "backend", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Region, new() { Name = "Status", Exact = true })
            .GetByRole(AriaRole.Button, new() { Name = "Actions for backend", Exact = true }).ClickAsync();
        await page.GetByText("Create demo account", new() { Exact = true }).ClickAsync();
        await Button(page, "Notifications").ClickAsync();
        await page.GetByText("Demo account created.", new() { Exact = true }).WaitForAsync(new() { Timeout = 90_000 });
    }

    internal static async Task VerifyLoginAsync(IBrowser browser, string url, string password, string? videoPath)
    {
        await using var recording = await BrowserRecording.StartAsync(browser, videoPath);
        var page = recording.Page;
        Console.Error.WriteLine("Signing in through the real builder UI.");
        await page.GotoAsync(url);
        await SignInAsync(page, password);
        Console.Error.WriteLine("Signing out and verifying the sign-in screen.");
        await Button(page, "Sign out").ClickAsync();
        await Button(page, "Sign in").WaitForAsync();
        Console.Error.WriteLine("Signing in again with the same account.");
        await SignInAsync(page, password);
    }

    private static async Task SignInAsync(IPage page, string password)
    {
        await page.GetByRole(AriaRole.Textbox, new() { Name = "Username", Exact = true }).FillAsync("demo");
        await page.GetByRole(AriaRole.Textbox, new() { Name = "Password", Exact = true }).FillAsync(password);
        await Button(page, "Sign in").ClickAsync();
        await Button(page, "Sign out").WaitForAsync();
    }
}

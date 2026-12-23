using Microsoft.Playwright;

namespace Starlights.Integration.E2E.Tests.Pages;

internal sealed class AspireDashboardPage(IPage page, Uri address)
{
    internal async Task CreateDemoAccountAsync(string password)
    {
        await page.GotoAsync(address.AbsoluteUri);
        await SetDemoPasswordAsync(password);
        await page.GetByRole(AriaRole.Link, new() { Name = "backend", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Region, new() { Name = "Status", Exact = true })
            .GetByRole(AriaRole.Button, new() { Name = "Actions for backend", Exact = true }).ClickAsync();
        await page.GetByText("Create demo account", new() { Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Notifications", Exact = true }).ClickAsync();
        await page.GetByText("Demo account created.", new() { Exact = true })
            .WaitForAsync(new() { Timeout = 90_000 });
    }

    private async Task SetDemoPasswordAsync(string password)
    {
        await page.GetByRole(AriaRole.Link, new() { Name = "verification-demo-password", Exact = true }).ClickAsync();
        var value = page.GetByRole(AriaRole.Region, new() { Name = "Value", Exact = true });
        await value.Locator("input[type=password]").FillAsync(password);
        await value.GetByRole(AriaRole.Checkbox, new() { Name = "Save to user secrets" }).UncheckAsync();
        await value.GetByRole(AriaRole.Button, new() { Name = "Set parameter", Exact = true }).ClickAsync();
        await value.GetByRole(AriaRole.Button, new() { Name = "Delete value", Exact = true }).WaitForAsync();
    }
}

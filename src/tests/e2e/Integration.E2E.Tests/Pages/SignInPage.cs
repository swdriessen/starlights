using Microsoft.Playwright;

namespace Starlights.Integration.E2E.Tests.Pages;

internal sealed class SignInPage(IPage page, Uri address)
{
    internal ILocator SignOutButton => page.GetByRole(AriaRole.Button, new() { Name = "Sign out", Exact = true });

    internal async Task OpenAsync()
    {
        await page.GotoAsync(address.AbsoluteUri);
        await Assertions.Expect(page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }))
            .ToBeVisibleAsync();
    }

    internal async Task SignInAsync(string username, string password)
    {
        await page.GetByRole(AriaRole.Textbox, new() { Name = "Username", Exact = true }).FillAsync(username);
        await page.GetByRole(AriaRole.Textbox, new() { Name = "Password", Exact = true }).FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }).ClickAsync();
    }
}

using Microsoft.Playwright;

namespace Starlights.Integration.E2E.Tests.Pages;

internal sealed class AccountPage(IPage page, Uri address)
{
    internal async Task RegisterAsync(string username, string email, string password)
    {
        await page.GotoAsync(new Uri(address, "/account/register").AbsoluteUri);
        await page.GetByLabel("Username", new() { Exact = true }).FillAsync(username);
        await page.GetByLabel("Email address").FillAsync(email);
        await page.GetByLabel("Password").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Register", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Status).WaitForAsync();
    }

    internal async Task OpenConfirmationAsync(Uri link)
    {
        await page.GotoAsync(link.AbsoluteUri);
        await page.GetByLabel("Password").WaitForAsync();
    }

    internal async Task ConfirmAsync(string password)
    {
        await page.GetByLabel("Password").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Confirm email", Exact = true }).ClickAsync();
        await page.GetByText("Email confirmed. Please sign in.").WaitForAsync();
    }

    internal async Task SignInAsync(string email, string password)
    {
        await page.GetByLabel("Username or email").FillAsync(email);
        await page.GetByLabel("Password").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }).ClickAsync();
        await page.WaitForURLAsync("**/builder/**");
    }

    internal async Task OpenSettingsAsync()
    {
        await page.GotoAsync(new Uri(address, "/account/settings").AbsoluteUri);
        await page.GetByRole(AriaRole.Heading, new() { Name = "Account settings" }).WaitForAsync();
    }

    internal async Task ChangePasswordAsync(string currentPassword, string newPassword)
    {
        await page.GetByRole(AriaRole.Link, new() { Name = "Change password", Exact = true }).ClickAsync();
        await page.GetByLabel("Current password").FillAsync(currentPassword);
        await page.GetByLabel("New password").FillAsync(newPassword);
        await page.GetByRole(AriaRole.Button, new() { Name = "Change password", Exact = true }).ClickAsync();
        await page.GetByText("Password changed. Your current session remains signed in.").WaitForAsync();
    }

    internal async Task SignOutAsync()
    {
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign out", Exact = true }).ClickAsync();
        await page.GetByLabel("Username or email").WaitForAsync();
    }

    internal async Task RequestEmailChangeAsync(string newEmail, string password)
    {
        await page.GetByRole(AriaRole.Link, new() { Name = "Add or change email", Exact = true }).ClickAsync();
        await page.GetByLabel("New email address").FillAsync(newEmail);
        await page.GetByLabel("Password").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Send confirmation", Exact = true }).ClickAsync();
        await page.GetByRole(AriaRole.Status).WaitForAsync();
    }

    internal async Task ConfirmEmailChangeAsync(Uri link)
    {
        await page.GotoAsync(link.AbsoluteUri);
        await page.GetByRole(AriaRole.Button, new() { Name = "Confirm email change", Exact = true }).ClickAsync();
        await page.GetByText("Completed. Please sign in.").WaitForAsync();
    }
}

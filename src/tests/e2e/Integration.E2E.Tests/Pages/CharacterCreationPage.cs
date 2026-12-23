using Microsoft.Playwright;

namespace Starlights.Integration.E2E.Tests.Pages;

internal sealed class CharacterCreationPage(IPage page, Uri address)
{
    internal async Task OpenAsync()
    {
        await page.GotoAsync(new Uri(address, "/characters/create").AbsoluteUri);
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Create a character", Exact = true }))
            .ToBeVisibleAsync();
    }

    internal async Task<IResponse> CreateAsync(string name, string contentLabel)
    {
        await page.GetByRole(AriaRole.Textbox, new() { Name = "Character name", Exact = true }).FillAsync(name);
        await page.GetByRole(AriaRole.Combobox, new() { Name = "Ruleset and content", Exact = true })
            .SelectOptionAsync(new SelectOptionValue { Label = contentLabel });
        return await page.RunAndWaitForResponseAsync(
            () => page.GetByRole(AriaRole.Button, new() { Name = "Create character", Exact = true }).ClickAsync(),
            response => response.Request.Method == "POST" && new Uri(response.Url).AbsolutePath == "/api/characters");
    }
}

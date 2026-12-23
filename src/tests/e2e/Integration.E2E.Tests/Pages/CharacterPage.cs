using Microsoft.Playwright;

namespace Starlights.Integration.E2E.Tests.Pages;

internal sealed class CharacterPage(IPage page)
{
    internal async Task OpenAsync(Uri address)
    {
        await page.GotoAsync(address.AbsoluteUri);
    }

    internal ILocator Name(string name)
    {
        return page.GetByRole(AriaRole.Heading, new() { Name = name, Exact = true, Level = 1 });
    }
}

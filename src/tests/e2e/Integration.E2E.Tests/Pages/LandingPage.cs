using Microsoft.Playwright;

namespace Starlights.Integration.E2E.Tests.Pages;

internal sealed class LandingPage(IPage page, Uri address)
{
    private ILocator Navigation => page.GetByRole(AriaRole.Navigation, new() { Name = "Main navigation" });

    internal ILocator HeroHeading =>
        page.GetByRole(AriaRole.Heading, new() { Name = "A tabletop role-playing toolset", Exact = true });

    internal async Task OpenAsync()
    {
        await page.GotoAsync(address.AbsoluteUri);
        await Assertions.Expect(Navigation).ToBeVisibleAsync();
    }

    internal async Task PrepareForFullPageScreenshotAsync()
    {
        var images = page.Locator("img");
        var count = await images.CountAsync();
        for (var index = 0; index < count; index++)
        {
            var image = images.Nth(index);
            await image.ScrollIntoViewIfNeededAsync();
            await Assertions.Expect(image).ToHaveJSPropertyAsync("complete", true);
            await image.EvaluateAsync("image => image.decode()");
        }

        await page.GetByRole(AriaRole.Contentinfo).ScrollIntoViewIfNeededAsync();
        await page.EvaluateAsync("() => window.scrollTo({ top: 0, behavior: 'instant' })");
    }
}

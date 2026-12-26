using Microsoft.Playwright;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Starlights.Integration.E2E.Tests.Hosting;
using Starlights.Integration.E2E.Tests.Pages;

namespace Starlights.Integration.E2E.Tests;

/// <summary>
/// Exercises the landing page against a disposable, real Aspire application.
/// </summary>
[TestClass]
[Ignore("Temporarily disabled while existing E2E tests are reworked for the account gateway.")]
public sealed class LandingNavigationTests(TestContext testContext)
{
    private static E2EApplication? _application;
    private E2EHost? _host;

    private E2EHost Host => _host ?? throw new InvalidOperationException("The landing browser is not initialized.");

    /// <summary>
    /// Starts the application for the landing test class.
    /// </summary>
    [ClassInitialize]
    public static async Task StartApplicationAsync(TestContext context)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        _application = await E2EHost.CreateBuilder(context)
            .WithLandingApp()
            .BuildApplicationAsync(timeout.Token);
    }

    /// <summary>
    /// Stops the application after the landing tests complete.
    /// </summary>
    [ClassCleanup]
    public static async Task StopApplicationAsync()
    {
        if (_application is not null)
        {
            await _application.DisposeAsync();
            _application = null;
        }
    }

    /// <summary>
    /// Starts an isolated browser and recording for each landing test.
    /// </summary>
    [TestInitialize]
    public async Task StartBrowserAsync()
    {
        _host = await E2EHost.CreateBuilder(testContext)
            .WithApplication(_application ?? throw new InvalidOperationException("The landing application is not initialized."))
            .WithVideo("landing-screenshot.webm")
            .WithViewport(1920, 1080)
            .BuildAsync(testContext.CancellationToken);
    }

    /// <summary>
    /// Finalizes the recording and releases the browser.
    /// </summary>
    [TestCleanup]
    public async Task StopBrowserAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }

    /// <summary>
    /// Captures the landing viewport and full page while retaining the browser video.
    /// </summary>
    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public async Task Screenshots()
    {
        // arrange
        var landing = Host.GetPage<LandingPage>();

        // act
        await landing.OpenAsync();
        await landing.PrepareForFullPageScreenshotAsync();
        await Host.TakeScreenshotAsync("landing-viewport.png", fullPage: false);
        await Host.TakeScreenshotAsync("landing-page.png");

        // assert                
        await Assertions.Expect(landing.HeroHeading).ToBeInViewportAsync();
    }
}

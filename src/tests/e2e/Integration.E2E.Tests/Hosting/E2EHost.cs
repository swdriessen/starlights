using Microsoft.Playwright;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Starlights.Integration.E2E.Tests.Hosting;

internal sealed class E2EHost : IAsyncDisposable
{
    private readonly TestContext _testContext;
    private readonly string _artifactDirectory;
    private readonly string _videoPath;
    private readonly ViewportSize _viewport;
    private readonly bool _enableDashboard;
    private readonly int? _slowMo;
    private readonly Stack<Func<ValueTask>> _cleanupActions = new();
    private IPage? _page;
    private Uri? _address;
    private Uri? _dashboardAddress;

    internal E2EHost(TestContext testContext, string videoFileName, ViewportSize viewport, bool enableDashboard, int? slowMo)
    {
        _testContext = testContext;
        _viewport = viewport;
        _enableDashboard = enableDashboard;
        _slowMo = slowMo;
        var resultsDirectory = testContext.TestResultsDirectory;
        if (resultsDirectory is null)
        {
            throw new InvalidOperationException("The test results directory is unavailable.");
        }

        var className = testContext.FullyQualifiedTestClassName;
        if (className is null)
        {
            throw new InvalidOperationException("The current test class name is unavailable.");
        }

        _artifactDirectory = Path.Combine(resultsDirectory, className[(className.LastIndexOf('.') + 1)..],
            Guid.NewGuid().ToString("N"));
        _videoPath = Path.Combine(_artifactDirectory, videoFileName);
    }

    internal IPage Page
    {
        get
        {
            if (_page is null)
            {
                throw new InvalidOperationException("The E2E browser is not initialized.");
            }

            return _page;
        }
    }

    internal Uri Address
    {
        get
        {
            if (_address is null)
            {
                throw new InvalidOperationException("The E2E endpoint is not initialized.");
            }

            return _address;
        }
    }

    internal Uri DashboardAddress
    {
        get
        {
            if (_dashboardAddress is null)
            {
                throw new InvalidOperationException("Enable the Aspire dashboard with WithDashboard().");
            }

            return _dashboardAddress;
        }
    }

    internal static E2EHostBuilder CreateBuilder(TestContext testContext)
    {
        return new(testContext);
    }

    internal async Task TakeScreenshotAsync(string fileName, bool fullPage = true)
    {
        var path = Path.Combine(_artifactDirectory, fileName);
        await Page.ScreenshotAsync(new()
        {
            Path = path,
            FullPage = fullPage,
            Animations = ScreenshotAnimations.Disabled
        });
        _testContext.AddResultFile(path);
        _testContext.WriteLine($"Screenshot: {path}");
    }

    internal async Task StartAsync(string? endpointResource, string? hostName,
        IReadOnlyList<string> requiredResources, E2EApplication? sharedApplication,
        IIntegrationHost? integrationHost, CancellationToken cancellationToken)
    {
        if (integrationHost is not null)
        {
            using var client = integrationHost.CreateClient();
            _address = client.BaseAddress
                ?? throw new InvalidOperationException("The integration host endpoint is unavailable.");
        }

        var application = sharedApplication;
        if (application is null && integrationHost is null)
        {
            if (endpointResource is null)
            {
                throw new InvalidOperationException("Select an E2E endpoint with WithEndpoint().");
            }

            application = await E2EApplication.StartAsync(
                endpointResource, hostName, requiredResources, _enableDashboard, cancellationToken);
            _cleanupActions.Push(application.DisposeAsync);
        }

        if (application is not null)
        {
            _address = application.Address;
            if (_enableDashboard)
            {
                _dashboardAddress = application.DashboardAddress;
            }
        }

        await StartBrowserAsync();
    }

    private async Task StartBrowserAsync()
    {
        var playwright = await Playwright.CreateAsync();
        _cleanupActions.Push(() =>
        {
            playwright.Dispose();
            return ValueTask.CompletedTask;
        });
        var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true, SlowMo = _slowMo });
        _cleanupActions.Push(async () => await browser.CloseAsync());
        var context = await browser.NewContextAsync(new()
        {
            IgnoreHTTPSErrors = _enableDashboard,
            ViewportSize = _viewport,
            RecordVideoDir = _artifactDirectory,
            RecordVideoSize = new()
            {
                Width = _viewport.Width,
                Height = _viewport.Height
            }
        });
        _cleanupActions.Push(async () =>
        {
            await context.CloseAsync();
            if (_page is not null)
            {
                await SaveVideoAsync(_page);
            }
        });
        _page = await context.NewPageAsync();
        _page.SetDefaultTimeout(30_000);
    }

    private async Task SaveVideoAsync(IPage page)
    {
        var video = page.Video ?? throw new InvalidOperationException("The browser did not record a video.");

        await video.SaveAsAsync(_videoPath);
        await video.DeleteAsync();
        _testContext.AddResultFile(_videoPath);
        _testContext.WriteLine($"Video: {_videoPath}");
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        List<Exception> errors = [];
        while (_cleanupActions.TryPop(out var cleanup))
        {
            try
            {
                await cleanup();
            }
            catch (Exception error)
            {
                // A failed recording must not prevent the remaining resources from being released.
                errors.Add(error);
            }
        }

        if (errors.Count > 0)
        {
            throw new AggregateException("E2E host cleanup failed.", errors);
        }
    }
}

using Microsoft.Playwright;

namespace Starlights.Cli;

/// <summary>A 1080p browser context whose page is optionally recorded to a WebM file when the context closes.</summary>
internal sealed class BrowserRecording : IAsyncDisposable
{
    private const int _width = 1920;
    private const int _height = 1080;

    private readonly IBrowserContext _context;
    private readonly string? _videoPath;

    private BrowserRecording(IBrowserContext context, IPage page, string? videoPath)
    {
        _context = context;
        Page = page;
        _videoPath = videoPath;
    }

    internal IPage Page { get; }

    internal static async Task<BrowserRecording> StartAsync(IBrowser browser, string? videoPath, bool ignoreHttpsErrors = false)
    {
        var options = new BrowserNewContextOptions
        {
            IgnoreHTTPSErrors = ignoreHttpsErrors,
            ViewportSize = new() { Width = _width, Height = _height },
        };
        if (videoPath is not null)
        {
            options.RecordVideoDir = Path.GetDirectoryName(videoPath);
            options.RecordVideoSize = new() { Width = _width, Height = _height };
        }
        var context = await browser.NewContextAsync(options);
        return new BrowserRecording(context, await context.NewPageAsync(), videoPath);
    }

    public async ValueTask DisposeAsync()
    {
        var video = Page.Video;
        await _context.CloseAsync();
        if (video is null || _videoPath is null)
        {
            return;
        }
        try
        {
            await video.SaveAsAsync(_videoPath);
            await video.DeleteAsync();
        }
        catch (PlaywrightException exception)
        {
            // A missing video must not hide the journey's own outcome.
            Console.Error.WriteLine($"Video was not saved: {exception.Message}");
        }
    }
}

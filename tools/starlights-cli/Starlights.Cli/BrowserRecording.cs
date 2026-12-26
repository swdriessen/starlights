using Microsoft.Playwright;

namespace Starlights.Cli;

/// <summary>A browser context whose page is optionally recorded to a WebM file when the context closes.</summary>
internal sealed class BrowserRecording : IAsyncDisposable
{
    private readonly IBrowserContext _context;
    private readonly string? _videoPath;

    private BrowserRecording(IBrowserContext context, IPage page, string? videoPath)
    {
        _context = context;
        Page = page;
        _videoPath = videoPath;
    }

    internal IPage Page { get; }

    internal static async Task<BrowserRecording> StartAsync(IBrowser browser, string? videoPath, int resolution, bool ignoreHttpsErrors = false)
    {
        var width = resolution * 16 / 9;
        var options = new BrowserNewContextOptions
        {
            IgnoreHTTPSErrors = ignoreHttpsErrors,
            ViewportSize = new() { Width = width, Height = resolution }
        };
        if (videoPath is not null)
        {
            options.RecordVideoDir = Path.GetDirectoryName(videoPath);
            options.RecordVideoSize = new() { Width = width, Height = resolution };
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

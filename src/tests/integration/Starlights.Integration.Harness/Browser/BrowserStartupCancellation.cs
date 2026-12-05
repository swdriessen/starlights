using Microsoft.Extensions.Hosting;

namespace Starlights.Integration.Browser;

internal sealed class BrowserStartupCancellation(
    IHostApplicationLifetime lifetime,
    CancellationToken startupToken) : IHostedService, IDisposable
{
    private CancellationTokenRegistration _cancellation;
    private CancellationTokenRegistration _started;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _cancellation = startupToken.Register(lifetime.StopApplication);
        _started = lifetime.ApplicationStarted.Register(() => _cancellation.Dispose());
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Dispose();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _started.Dispose();
        _cancellation.Dispose();
    }
}

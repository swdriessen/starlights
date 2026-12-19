using Starlights.Integration.Extensions;

namespace Starlights.Integration;

/// <summary>
/// Owns the browser environment and host lifecycle for an integration test.
/// </summary>
public abstract class BrowserIntegrationTestBase : IntegrationTestBase
{
    private IntegrationHost? _host;

    /// <summary>
    /// Gets the browser host owned by the current test.
    /// </summary>
    protected IntegrationHost Host =>
        _host ?? throw new InvalidOperationException("The browser integration host is not initialized.");

    /// <summary>
    /// Initializes the browser environment and integration host for the current test.
    /// </summary>
    [TestInitialize]
    public async Task InitializeBrowserIntegrationHostAsync()
    {
        var builder = IntegrationHost.CreateBuilder()
            .WithBrowserEnvironment()
            .WithTestContext(TestContext);
        ConfigureIntegrationHost(builder);
        _host = await builder.BuildAsync(TestContext.CancellationToken);
    }

    /// <summary>
    /// Disposes the browser host owned by the current test.
    /// </summary>
    [TestCleanup]
    public async Task CleanupBrowserIntegrationHostAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
            _host = null;
        }
    }

    /// <summary>
    /// Configures the browser host builder before construction.
    /// </summary>
    /// <param name="builder">The host builder to configure.</param>
    protected virtual void ConfigureIntegrationHost(IntegrationHostBuilder builder)
    {
    }
}

using Starlights.Integration.Extensions;

namespace Starlights.Integration;

/// <summary>
/// Owns the browser environment and host lifecycle for an integration test.
/// </summary>
public abstract class BrowserIntegrationTestBase : IntegrationTestBase
{
    private IIntegrationHost? _host;

    /// <summary>
    /// Gets the browser host owned by the current test.
    /// </summary>
    protected IIntegrationHost Host =>
        _host ?? throw new InvalidOperationException("The browser integration host is not initialized.");

    /// <summary>Gets the default in-process browser host when Aspire is not selected.</summary>
    protected IntegrationHost KestrelHost => Host as IntegrationHost
        ?? throw new InvalidOperationException("This test uses the Aspire browser host.");

    /// <summary>Gets whether this test uses an isolated Aspire browser host.</summary>
    protected virtual bool UseAspire => false;

    /// <summary>
    /// Initializes the browser environment and integration host for the current test.
    /// </summary>
    [TestInitialize]
    public async Task InitializeBrowserIntegrationHostAsync()
    {
        var builder = IntegrationHost.CreateBuilder().WithStarlightsApplication()
            .WithTestContext(TestContext, UseAspire ? TimeSpan.FromSeconds(300) : default);
        if (!UseAspire)
        {
            builder.WithStarlightsApplication().WithBrowserEnvironment();
        }
        ConfigureIntegrationHost(builder);
        _host = UseAspire
            ? await builder.BuildAspireAsync(TestContext.CancellationToken)
            : await builder.BuildAsync(TestContext.CancellationToken);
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

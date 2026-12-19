using Starlights.Integration.Extensions;

namespace Starlights.Integration;

/// <summary>
/// Owns the environment and host lifecycle for an integration test.
/// </summary>
public abstract class NewIntegrationTestBase : IntegrationTestBase
{
    private IntegrationTestEnvironment? _environment;
    private IntegrationHost? _host;

    /// <summary>
    /// Gets the isolated environment owned by the current test.
    /// </summary>
    protected IntegrationTestEnvironment Environment =>
        _environment ?? throw new InvalidOperationException("The integration test environment is not initialized.");

    /// <summary>
    /// Gets the host owned by the current test.
    /// </summary>
    protected IntegrationHost Host =>
        _host ?? throw new InvalidOperationException("The integration test host is not initialized.");

    /// <summary>
    /// Initializes isolated storage and the integration host for the current test.
    /// </summary>
    [TestInitialize]
    public async Task InitializeIntegrationHostAsync()
    {
        try
        {
            var builder = IntegrationHost.CreateBuilder()
                .WithTestContext(TestContext);
            ConfigureIntegrationHost(builder);

            if (builder.UseBrowserEnvironment)
            {
                _host = await BuildIntegrationHostAsync(builder);
                return;
            }

            _environment = new IntegrationTestEnvironment();
            builder.WithTestEnvironment(_environment);
            await ConfigureIntegrationStorageAsync(builder);
            _host = await BuildIntegrationHostAsync(builder);
        }
        catch
        {
            if (_environment is not null)
            {
                await _environment.DisposeAsync();
            }

            _environment = null;
            throw;
        }
    }

    /// <summary>
    /// Disposes the integration host and isolated environment owned by the current test.
    /// </summary>
    [TestCleanup]
    public async Task CleanupIntegrationHostAsync()
    {
        try
        {
            if (_host is not null)
            {
                await _host.DisposeAsync();
                _host = null;
            }
        }
        finally
        {
            if (_environment is not null)
            {
                await _environment.DisposeAsync();
                _environment = null;
            }
        }
    }

    /// <summary>
    /// Configures the host builder before storage initialization and construction.
    /// </summary>
    /// <param name="builder">The host builder to configure.</param>
    protected virtual void ConfigureIntegrationHost(IntegrationHostBuilder builder)
    {
    }

    /// <summary>
    /// Configures the isolated application storage used by the host.
    /// </summary>
    /// <param name="builder">The host builder to configure.</param>
    protected virtual Task ConfigureIntegrationStorageAsync(IntegrationHostBuilder builder)
    {
        return builder.WithIsolatedApplicationStorageAsync(
            Environment.DataDirectory,
            TestContext.CancellationToken);
    }

    /// <summary>
    /// Builds the configured integration host.
    /// </summary>
    /// <param name="builder">The configured host builder.</param>
    /// <returns>The constructed integration host.</returns>
    protected virtual Task<IntegrationHost> BuildIntegrationHostAsync(IntegrationHostBuilder builder)
    {
        return Task.FromResult(builder.Build());
    }
}

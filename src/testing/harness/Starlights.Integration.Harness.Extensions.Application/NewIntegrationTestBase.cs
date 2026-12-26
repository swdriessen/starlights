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
            _environment = new IntegrationTestEnvironment();
            _host = await CreateIntegrationHostAsync();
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
    /// Restarts the application while retaining this test's isolated storage.
    /// </summary>
    protected async Task RestartIntegrationHostAsync()
    {
        await Host.DisposeAsync();
        _host = null;
        _host = await CreateIntegrationHostAsync();
    }

    private async Task<IntegrationHost> CreateIntegrationHostAsync()
    {
        var builder = IntegrationHost.CreateBuilder().WithStarlightsApplication()
            .WithStarlightsApplication()
            .WithTestEnvironment(Environment)
            .WithTestContext(TestContext);
        ConfigureIntegrationHost(builder);
        await ConfigureIntegrationStorageAsync(builder);
        return builder.Build();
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

}

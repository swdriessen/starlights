namespace Starlights.Integration.Extensions;

public static partial class IntegrationHostBuilderExtensions
{
    /// <summary>
    /// Configures hosts built by this builder to share the specified test environment.
    /// </summary>
    /// <param name="builder">The integration host builder.</param>
    /// <param name="environment">The test-owned environment shared by the hosts.</param>
    /// <returns>The configured builder.</returns>
    public static IntegrationHostBuilder WithTestEnvironment(
        this IntegrationHostBuilder builder,
        IntegrationTestEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(environment);

        return builder.ConfigureOptions(options =>
        {
            environment.ThrowIfDisposed();
            options.UniqueIntegrationIdentifier = environment.UniqueIntegrationIdentifier;
            options.DataDirectory = environment.DataDirectory;
        });
    }

    /// <summary>
    /// Configures the host to use the application's authentication instead of the default test identity.
    /// </summary>
    /// <param name="builder">The integration host builder.</param>
    /// <returns>The configured builder.</returns>
    public static IntegrationHostBuilder WithRealAuthentication(this IntegrationHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.ConfigureOptions(options => options.UseTestAuthentication = false);
    }

    /// <summary>
    /// Configures the integration host to use a console activity processor for OpenTelemetry tracing.
    /// </summary>
    public static IntegrationHostBuilder WithConsoleActivityProcessor(this IntegrationHostBuilder builder)
    {
        builder.ConfigureOptions(o => o.UseConsoleActivityProcessor = true);
        return builder;
    }

    /// <summary>
    /// Configures the integration host to export approved Character revision metrics to the console.
    /// </summary>
    public static IntegrationHostBuilder WithConsoleMetricExporter(this IntegrationHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.ConfigureOptions(options => options.UseConsoleMetricExporter = true);
    }
}

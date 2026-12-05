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
    /// Configures telemetry independently from the host's storage and authentication environment.
    /// </summary>
    public static IntegrationHostBuilder WithTelemetryEnvironment(
        this IntegrationHostBuilder builder,
        Action<IntegrationTelemetryEnvironmentBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        var telemetry = new IntegrationTelemetryEnvironmentBuilder();
        configure(telemetry);
        return builder.WithTelemetryEnvironment(telemetry.Build());
    }

    /// <summary>
    /// Shares immutable telemetry settings while retaining independently owned providers in each host.
    /// </summary>
    public static IntegrationHostBuilder WithTelemetryEnvironment(
        this IntegrationHostBuilder builder,
        IntegrationTelemetryEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(environment);
        return builder.ConfigureOptions(options => options.TelemetryEnvironment = environment);
    }
}

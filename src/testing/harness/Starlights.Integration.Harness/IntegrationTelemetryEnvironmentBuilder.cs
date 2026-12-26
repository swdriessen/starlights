namespace Starlights.Integration;

/// <summary>
/// Builds immutable telemetry settings for independently owned integration hosts.
/// </summary>
public sealed class IntegrationTelemetryEnvironmentBuilder
{
    private bool _useConsoleActivityProcessor;
    private bool _useConsoleMetricExporter;
    private bool _useAspireDashboard;
    private bool _useEntityFrameworkCoreInstrumentation;

    /// <summary>
    /// Configures safe activity output to the console.
    /// </summary>
    public IntegrationTelemetryEnvironmentBuilder WithConsoleActivityProcessor(bool enabled = true)
    {
        _useConsoleActivityProcessor = enabled;
        return this;
    }

    /// <summary>
    /// Configures approved cumulative revision metric output to the console.
    /// </summary>
    public IntegrationTelemetryEnvironmentBuilder WithConsoleMetricExporter(bool enabled = true)
    {
        _useConsoleMetricExporter = enabled;
        return this;
    }

    /// <summary>
    /// Configures telemetry export to the local standalone Aspire dashboard.
    /// </summary>
    public IntegrationTelemetryEnvironmentBuilder WithAspireDashboard(bool enabled = true)
    {
        _useAspireDashboard = enabled;
        return this;
    }

    /// <summary>
    /// Retains production tracing with EF instrumentation; use only in exclusive telemetry tests.
    /// </summary>
    public IntegrationTelemetryEnvironmentBuilder WithEntityFrameworkCoreInstrumentation(bool enabled = true)
    {
        _useEntityFrameworkCoreInstrumentation = enabled;
        return this;
    }

    /// <summary>
    /// Creates a snapshot that does not change when this builder is reused.
    /// </summary>
    public IntegrationTelemetryEnvironment Build()
    {
        return new IntegrationTelemetryEnvironment(_useConsoleActivityProcessor, _useConsoleMetricExporter,
            _useAspireDashboard, _useEntityFrameworkCoreInstrumentation);
    }
}

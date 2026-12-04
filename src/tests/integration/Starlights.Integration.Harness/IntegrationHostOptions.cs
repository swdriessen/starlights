using System.Reflection;

namespace Starlights.Integration;

public class IntegrationHostOptions
{
    /// <summary>
    /// Gets or sets the timeout duration for integration tests.
    /// </summary>
    public TimeSpan TestTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets a value indicating whether to use the console activity processor.
    /// </summary>
    public bool UseConsoleActivityProcessor { get; set; }

    /// <summary>
    /// Gets or sets whether to write approved cumulative metrics to the console.
    /// </summary>
    public bool UseConsoleMetricExporter { get; set; }

    /// <summary>
    /// Gets or sets whether to export application telemetry to the local Aspire dashboard.
    /// </summary>
    public bool UseAspireDashboard { get; set; }

    /// <summary>
    /// Gets or sets a unique identifier for the integration environment to be used for uniqueness of individual tests.
    /// </summary>
    public string UniqueIntegrationIdentifier { get; set; } = Guid.NewGuid().ToString("N")[..12];

    /// <summary>
    /// Gets or sets the temporary data directory owned by the integration test environment.
    /// </summary>
    public string? DataDirectory { get; set; }

    /// <summary>
    /// Gets or sets whether the host uses its default integration-test authentication.
    /// </summary>
    public bool UseTestAuthentication { get; set; } = true;

    /// <summary>
    /// Gets or sets the assemblies to scan for <see cref="IDriver"/> implementations.
    /// </summary>
    public Assembly[] DriverAssemblies { get; set; } = [];

    /// <summary>
    /// Gets or sets the assemblies to scan for domain event handlers. By default, it includes the assembly containing the <see cref="IntegrationHost"/> class.
    /// </summary>
    public Assembly[] EventHandlerAssemblies { get; set; } = [typeof(IntegrationHost).Assembly];
}

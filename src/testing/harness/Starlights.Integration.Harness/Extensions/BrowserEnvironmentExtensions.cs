namespace Starlights.Integration.Extensions;

/// <summary>
/// Opts into host-owned loopback HTTP resources without changing default integration hosts.
/// </summary>
public static class BrowserEnvironmentExtensions
{
    /// <summary>
    /// Selects an isolated browser environment. Complete setup using BuildAsync().
    /// </summary>
    public static IntegrationHostBuilder WithBrowserEnvironment(this IntegrationHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseBrowserEnvironment = true;
        return builder;
    }
}

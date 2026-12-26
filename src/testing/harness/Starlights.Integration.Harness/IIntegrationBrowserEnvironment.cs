namespace Starlights.Integration;

/// <summary>
/// Provides browser-host origin and lifecycle state without coupling the core harness to a web application implementation.
/// </summary>
public interface IIntegrationBrowserEnvironment : IAsyncDisposable
{
    /// <summary>
    /// Gets the browser origin after readiness.
    /// </summary>
    Uri BaseAddress { get; }

    /// <summary>
    /// Gets the temporary data directory owned by the browser environment.
    /// </summary>
    string DataDirectory { get; }
}

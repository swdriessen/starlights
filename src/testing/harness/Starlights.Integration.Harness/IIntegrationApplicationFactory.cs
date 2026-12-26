namespace Starlights.Integration;

/// <summary>
/// Provides the application-factory operations required by the core integration host wrapper.
/// </summary>
public interface IIntegrationApplicationFactory : IDisposable, IAsyncDisposable
{
    /// <summary>Gets the application service provider.</summary>
    IServiceProvider Services { get; }

    /// <summary>Creates an HTTP client for the application origin.</summary>
    HttpClient CreateClient(Uri address);

    /// <summary>Creates a browser client for the application origin.</summary>
    HttpClient CreateBrowserClient(Uri address, bool handleCookies);
}

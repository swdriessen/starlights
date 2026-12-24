using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Application;
using Starlights.Integration.Authentication;

namespace Starlights.Integration;

/// <summary>
/// Integration host for running integration tests against the Starlights application.
/// </summary>
public class IntegrationHost : IIntegrationHost, IDisposable, IAsyncDisposable
{
    private readonly WebApplicationFactory<Starlights.Application.Program> _factory;
    private readonly AsyncServiceScope _scope;
    private readonly bool _useTestAuthentication;
    private readonly ConditionalWeakTable<HttpClient, Uri> _browserClients = new();
    private int _disposedValue;

    internal IntegrationHost(
        WebApplicationFactory<Starlights.Application.Program> factory,
        Dictionary<string, object> properties,
        bool useTestAuthentication,
        BrowserEnvironment? browserEnvironment = null)
    {
        _factory = factory;
        BrowserEnvironment = browserEnvironment;
        Properties = properties;
        _scope = _factory.Services.CreateAsyncScope();
        _useTestAuthentication = useTestAuthentication;
        Services = _scope.ServiceProvider;
    }

    /// <summary>
    /// Gets a dictionary of properties associated with this host, allowing for storage and retrieval of arbitrary data during integration tests.
    /// </summary>
    public Dictionary<string, object> Properties { get; }

    /// <summary>
    /// Gets the services available in this host, allowing for dependency resolution of application services during integration tests.
    /// </summary>
    public IServiceProvider Services { get; }

    /// <summary>
    /// Gets the host-owned loopback environment, or null for the default in-memory host.
    /// </summary>
    public BrowserEnvironment? BrowserEnvironment { get; }

    /// <summary>
    /// Creates a new HTTP client for making requests to the application, allowing for end-to-end testing of API endpoints and application behavior during integration tests.
    /// </summary>
    /// <returns>A new <see cref="HttpClient"/> instance for making requests to the application.</returns>
    public HttpClient CreateClient()
    {
        var address = BrowserEnvironment?.BaseAddress ?? new Uri("https://localhost");
        var tokensClient = _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = address, HandleCookies = false });
        return _factory.CreateDefaultClient(address, new IntegrationAntiforgeryHandler(tokensClient));
    }

    /// <summary>
    /// Creates a cookie-aware HTTPS client for a host configured with real authentication.
    /// </summary>
    /// <returns>A client that retains response cookies and does not automatically follow redirects.</returns>
    /// <exception cref="InvalidOperationException">The host is configured with test authentication.</exception>
    public HttpClient CreateBrowserClient()
    {
        return CreateBrowserClient(handleCookies: true);
    }

    /// <summary>
    /// Creates a raw HTTPS browser client with optional cookie handling.
    /// </summary>
    public HttpClient CreateBrowserClient(bool handleCookies)
    {
        if (_useTestAuthentication)
        {
            throw new InvalidOperationException(
                "A browser client requires a host configured with real authentication.");
        }

        var origin = BrowserEnvironment?.BaseAddress ?? new Uri("https://localhost");
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = origin,
            AllowAutoRedirect = false,
            HandleCookies = handleCookies
        });
        _browserClients.Add(client, origin);
        return client;
    }

    internal Uri GetBrowserOrigin(HttpClient browser)
    {
        return _browserClients.TryGetValue(browser, out var origin)
            ? origin
            : throw new ArgumentException(
                "A listener requires a browser client created by this host's CreateBrowserClient().", nameof(browser));
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing && Interlocked.Exchange(ref _disposedValue, 1) == 0)
        {
            try
            {
                _scope.Dispose();
            }
            finally
            {
                try
                {
                    _factory.Dispose();
                }
                finally
                {
                    BrowserEnvironment?.DisposeAsync().AsTask().GetAwaiter().GetResult();
                }
            }
        }
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Asynchronously disposes the host scope and application factory.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposedValue, 1) != 0)
        {
            return;
        }

        try
        {
            await _scope.DisposeAsync();
        }
        finally
        {
            try
            {
                await _factory.DisposeAsync();
            }
            finally
            {
                if (BrowserEnvironment is not null)
                {
                    await BrowserEnvironment.DisposeAsync();
                }

                GC.SuppressFinalize(this);
            }
        }
    }

    /// <summary>
    /// Creates a new instance of the <see cref="IntegrationHostBuilder"/> class, which can be used to configure and build an <see cref="IntegrationHost"/> for running integration tests against the Starlights application.
    /// </summary>
    /// <returns>A new <see cref="IntegrationHostBuilder"/> instance for configuring and building an <see cref="IntegrationHost"/>.</returns>
    public static IntegrationHostBuilder CreateBuilder()
    {
        return new();
    }
}

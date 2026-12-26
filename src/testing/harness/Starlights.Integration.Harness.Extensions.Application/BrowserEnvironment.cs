using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Starlights.Application;
using Starlights.Integration.Browser;
using Starlights.Modules.FileManagement.Storage;
using Starlights.Modules.Identity.Features.Antiforgery;
using Starlights.Platform.Hosting;

namespace Starlights.Integration;

/// <summary>
/// Host-owned isolated storage and a real loopback HTTP origin for external browser clients.
/// Dispose the IntegrationHost before using or deleting its environment's resources.
/// </summary>
public sealed class BrowserEnvironment : IIntegrationBrowserEnvironment
{
    private Uri? _baseAddress;
    internal IntegrationTestEnvironment Storage { get; } = new();

    internal BrowserEnvironment()
    {
    }

    /// <summary>
    /// Gets the OS-assigned origin after successful startup and readiness.
    /// </summary>
    public Uri BaseAddress => _baseAddress
        ?? throw new InvalidOperationException("The browser listener has not started.");

    /// <summary>
    /// Gets the temporary directory owned exclusively by this host.
    /// </summary>
    public string DataDirectory => Storage.DataDirectory;

    internal void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Explicit Listen ignores URLs. Remove both HTTPS port discovery settings as well.
        builder.UseSetting(WebHostDefaults.ServerUrlsKey, "");
        builder.UseSetting("https_port", "");
        builder.UseSetting("ANCM_HTTPS_PORT", "");
        builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", "");
    }

    internal void ConfigureFactory(WebApplicationFactory<Starlights.Application.Program> factory)
    {
        factory.UseKestrel(options =>
        {
            // Do not load application or inherited Kestrel:Endpoints configuration.
            options.Configure(new ConfigurationBuilder().Build());
            options.Listen(IPAddress.Loopback, 0);
        });
    }

    internal void ConfigureServices(IServiceCollection services, CancellationToken startupToken)
    {
        services.PostConfigure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme,
            options => options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest);
        services.PostConfigure<AntiforgeryOptions>(
            options => options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest);
        services.PostConfigure<HostOptions>(options =>
        {
            options.StartupTimeout = TimeSpan.FromSeconds(30);
            options.ShutdownTimeout = TimeSpan.FromSeconds(10);
        });
        services.RemoveAll<IFileContentStore>();
        services.AddSingleton<IFileContentStore>(new LocalBrowserFileContentStore(DataDirectory));
        // Do not construct the production Serilog/OTLP logging factory for this local fixture.
        services.RemoveAll<ILoggerFactory>();
        services.RemoveAll<ILoggerProvider>();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.Insert(0, ServiceDescriptor.Singleton<IHostedService>(provider =>
            new BrowserStartupCancellation(provider.GetRequiredService<IHostApplicationLifetime>(), startupToken)));
    }

    internal static bool IsProtectedConfiguration(ServiceDescriptor descriptor)
    {
        var type = descriptor.ServiceType;
        static bool IsProtectedType(Type type)
        {
            return type == typeof(IServer) || type == typeof(KestrelServerOptions) || type == typeof(ICurrentUser)
                || type.Namespace?.StartsWith("Microsoft.AspNetCore.Authentication", StringComparison.Ordinal) == true
                || type.Namespace?.StartsWith("Microsoft.AspNetCore.Antiforgery", StringComparison.Ordinal) == true;
        }

        return IsProtectedType(type) || (type.IsGenericType && type.GenericTypeArguments.Any(IsProtectedType));
    }

    internal async Task WaitUntilReadyAsync(IntegrationHost host, CancellationToken cancellationToken)
    {
        var server = host.Services.GetRequiredService<IServer>();
        if (server is not KestrelServer)
        {
            // Actual runtime may use an internal Kestrel implementation; inspect its assembly.
            if (server.GetType().Assembly != typeof(KestrelServer).Assembly)
            {
                throw new InvalidOperationException("A browser environment requires the factory's Kestrel server.");
            }
        }

        var addresses = server.Features.Get<IServerAddressesFeature>()?.Addresses;
        if (addresses is null || addresses.Count != 1
            || !Uri.TryCreate(addresses.Single(), UriKind.Absolute, out var address)
            || address.Scheme != Uri.UriSchemeHttp || address.Host != "127.0.0.1" || address.Port == 0)
        {
            throw new InvalidOperationException("The browser listener did not publish exactly one ephemeral loopback HTTP origin.");
        }

        _baseAddress = address;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var client = host.CreateBrowserClient();
        var antiforgery = await client.GetFromJsonAsync<AntiforgeryResponse>(
            "/api/identity/antiforgery", timeout.Token);
        if (string.IsNullOrWhiteSpace(antiforgery?.RequestToken) || string.IsNullOrWhiteSpace(antiforgery.HeaderName))
        {
            throw new InvalidOperationException("Browser antiforgery readiness returned an incomplete response.");
        }
    }

    /// <summary>
    /// Deletes this environment's storage after its owning host has stopped.
    /// Callers normally dispose the host, not this object.
    /// </summary>
    public ValueTask DisposeAsync()
    {
        return Storage.DisposeAsync();
    }
}

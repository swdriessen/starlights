using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Starlights.Application;
using Starlights.Integration.Authentication;
using Starlights.Integration.Eventing;
using Starlights.Modules.Identity.Data;
using Starlights.Platform.Eventing.EventPublisher;
using Starlights.Platform.Hosting;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Data.EntityFramework;

namespace Starlights.Integration;

/// <summary>
/// Creates isolated integration hosts for the Starlights application.
/// </summary>
public sealed class StarlightsApplicationIntegrationHostFactory : IStarlightsApplicationIntegrationHostFactory
{
    /// <inheritdoc />
    public IIntegrationHost Build(
        IntegrationHostOptions options,
        IReadOnlyList<Action<IServiceCollection>> configureServices,
        IReadOnlyDictionary<string, object> properties)
    {
        return BuildCore(options, configureServices, properties, null, CancellationToken.None);
    }

    /// <inheritdoc />
    public async Task<IIntegrationHost> BuildAsync(
        IntegrationHostOptions options,
        IReadOnlyList<Action<IServiceCollection>> configureServices,
        IReadOnlyDictionary<string, object> properties,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (options.DataDirectory is not null || options.UseTestAuthentication)
        {
            throw new InvalidOperationException(
                "Browser environments own storage and require real authentication; do not combine WithTestEnvironment() or test authentication.");
        }

        var environment = new BrowserEnvironment();
        IntegrationHost? host = null;
        try
        {
            options.UseTestAuthentication = false;
            options.DataDirectory = environment.DataDirectory;
            var browserServices = new List<Action<IServiceCollection>>(configureServices);
            await IsolatedApplicationStorageExtensions.ConfigureAsync(
                browserServices,
                environment.DataDirectory,
                cancellationToken,
                null);
            host = (IntegrationHost)BuildCore(
                options,
                browserServices,
                properties,
                environment,
                cancellationToken);
            await environment.WaitUntilReadyAsync(host, cancellationToken);
            return host;
        }
        catch (Exception setupError)
        {
            try
            {
                if (host is not null)
                {
                    await host.DisposeAsync();
                }
                else
                {
                    await environment.DisposeAsync();
                }
            }
            catch (Exception cleanupError)
            {
                throw new AggregateException("Browser setup and cleanup failed.", setupError, cleanupError);
            }

            throw;
        }
    }

    private static IIntegrationHost BuildCore(
        IntegrationHostOptions options,
        IReadOnlyList<Action<IServiceCollection>> configureServices,
        IReadOnlyDictionary<string, object> properties,
        BrowserEnvironment? browserEnvironment,
        CancellationToken startupToken)
    {
        ArgumentNullException.ThrowIfNull(options.TelemetryEnvironment);
        options.TelemetryEnvironment.ValidateAspireDashboard();
        var copiedProperties = new Dictionary<string, object>();
        foreach (var (key, value) in properties)
        {
            copiedProperties[key] = value;
        }

        var hostAccessor = new IntegrationHostAccessor();
        WebApplicationFactory<Starlights.Application.Program> factory =
            new WebApplicationFactory<Starlights.Application.Program>();
        factory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Integration");
            builder.UseSetting(WebHostDefaults.EnvironmentKey, "Integration");
            builder.UseSetting("INTEGRATION_ENVIRONMENT_UNIQUE_NAME", options.UniqueIntegrationIdentifier);
            builder.ConfigureAspireDashboard(options.TelemetryEnvironment);
            if (browserEnvironment is null)
            {
                builder.UseTestServer(testServerOptions => testServerOptions.PreserveExecutionContext = true);
            }
            else
            {
                browserEnvironment.ConfigureWebHost(builder);
            }

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ILoggerFactory>();
                services.AddLogging(logging => logging.ClearProviders().AddConsole()
                    .AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Error));

                if (options.UseTestAuthentication)
                {
                    services.RemoveAll<DbContextOptions<IdentityContext>>();
                    services.RemoveAll<IDbContextOptionsConfiguration<IdentityContext>>();
                    services.AddDbContext<IdentityContext>(db =>
                        db.UseInMemoryDatabase($"identity-{options.UniqueIntegrationIdentifier}"));
                    services.RemoveAll<ICurrentUser>();
                    services.AddSingleton<ICurrentUser, IntegrationCurrentUser>();
                    services.AddAuthentication(authentication =>
                    {
                        authentication.DefaultAuthenticateScheme = "IntegrationTests";
                        authentication.DefaultChallengeScheme = "IntegrationTests";
                    }).AddScheme<AuthenticationSchemeOptions, IntegrationAuthenticationHandler>("IntegrationTests", _ => { });
                }


                services.Configure<HostOptions>(hostOptions => hostOptions.ShutdownTimeout = TimeSpan.FromSeconds(30));
                services.AddSingleton(options);
                services.AddSingleton<BrowserRequestHandler>();
                services.AddSingleton<EventObserverCollection>();
                services.AddDomainEventHandlersFrom(options.EventHandlerAssemblies);
                services.RegisterDrivers(options.DriverAssemblies);
                services.AddSingleton(
                    _ => hostAccessor.Host ?? throw new InvalidOperationException("IntegrationHost is not initialized."));
                services.AddSingleton(provider =>
                    (IntegrationHost)provider.GetRequiredService<IIntegrationHost>());

                browserEnvironment?.ConfigureServices(services, startupToken);

                foreach (var configureServices in configureServices)
                {
                    var protectedConfiguration = browserEnvironment is null
                        ? []
                        : services.Where(BrowserEnvironment.IsProtectedConfiguration).ToArray();
                    configureServices(services);
                    if (browserEnvironment is not null
                        && !protectedConfiguration.SequenceEqual(
                            services.Where(BrowserEnvironment.IsProtectedConfiguration)))
                    {
                        throw new InvalidOperationException(
                            "Browser environments own server and authentication configuration; do not replace these registrations.");
                    }
                }

                services.ConfigureIntegrationTelemetry(options.TelemetryEnvironment);
            });
        });

        IntegrationHost? host = null;
        try
        {
            browserEnvironment?.ConfigureFactory(factory);
            var applicationFactory = new StarlightsWebApplicationFactory(factory);
            host = new IntegrationHost(applicationFactory, copiedProperties, options.UseTestAuthentication, browserEnvironment);
            hostAccessor.Host = host;
            return host;
        }
        catch (Exception setupError)
        {
            try
            {
                factory.Dispose();
            }
            catch (Exception cleanupError) when (browserEnvironment is not null)
            {
                throw new AggregateException("Browser startup and factory cleanup failed.", setupError, cleanupError);
            }

            throw;
        }
    }

    private sealed class IntegrationHostAccessor
    {
        public IIntegrationHost? Host { get; set; }
    }


    private sealed class StarlightsWebApplicationFactory : IIntegrationApplicationFactory
    {
        private readonly WebApplicationFactory<Starlights.Application.Program> _factory;

        public StarlightsWebApplicationFactory(WebApplicationFactory<Starlights.Application.Program> factory)
        {
            _factory = factory;
        }

        public IServiceProvider Services => _factory.Services;

        public HttpClient CreateClient(Uri address)
        {
            var tokensClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = address,
                HandleCookies = false
            });
            return _factory.CreateDefaultClient(address, new IntegrationAntiforgeryHandler(tokensClient));
        }

        public HttpClient CreateBrowserClient(Uri address, bool handleCookies)
        {
            return _factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = address,
                AllowAutoRedirect = false,
                HandleCookies = handleCookies
            });
        }

        public void Dispose()
        {
            _factory.Dispose();
        }

        public ValueTask DisposeAsync()
        {
            return _factory.DisposeAsync();
        }

    }
}

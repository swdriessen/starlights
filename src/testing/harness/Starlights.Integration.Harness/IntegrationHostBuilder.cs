using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Starlights.Application;
using Starlights.Integration.Eventing;
using Starlights.Integration.Authentication;
using Starlights.Modules.Identity.Data;
using Starlights.Platform.Hosting;
using Starlights.Integration.Extensions;
using Starlights.Platform.Eventing.EventPublisher;

namespace Starlights.Integration;

/// <summary>
/// Builder for creating an integration host.
/// </summary>
public class IntegrationHostBuilder
{
    private readonly List<Action<IServiceCollection>> _configureServices = [];
    private readonly List<Action<IntegrationHostOptions>> _configureOptionsCollection = [];
    internal bool UseBrowserEnvironment { get; set; }
    private bool _waitForAspireBuilder;
    private bool _stopAspireBuilder;

    /// <summary>
    /// Gets a collection of custom properties associated with the current instance.
    /// </summary>
    public Dictionary<string, object> Properties { get; } = [];

    /// <summary>Starts an isolated Aspire host with the configured test drivers.</summary>
    public async Task<IIntegrationHost> BuildAspireAsync(CancellationToken cancellationToken = default)
    {
        var options = new IntegrationHostOptions();
        foreach (var configure in _configureOptionsCollection)
        {
            configure(options);
        }
        return await AspireIntegrationHost.StartAsync(options, _configureServices, Properties,
            _waitForAspireBuilder, _stopAspireBuilder, cancellationToken);
    }

    /// <summary>Waits for the builder in an Aspire journey that uses it.</summary>
    public IntegrationHostBuilder WithAspireBuilder()
    {
        _waitForAspireBuilder = true;
        return this;
    }

    /// <summary>Leaves the isolated builder stopped for an independent account journey.</summary>
    public IntegrationHostBuilder WithAspireBuilderStopped()
    {
        _stopAspireBuilder = true;
        return this;
    }

    /// <summary>
    /// Adds a configuration action to customize the integration host options.
    /// </summary>
    public IntegrationHostBuilder ConfigureOptions(Action<IntegrationHostOptions> options)
    {
        _configureOptionsCollection.Add(options);
        return this;
    }

    public IntegrationHostBuilder ConfigureServices(Action<IServiceCollection> configureServices)
    {
        _configureServices.Add(configureServices);
        return this;
    }

    /// <summary>
    /// Adds a driver context to the integration host by registering the assembly containing the specified type and adding the type itself as a singleton service.
    /// </summary>
    public IntegrationHostBuilder RegisterDriverContext<T>() where T : class
    {
        return this.WithDriverAssemblies(typeof(T).Assembly)
            .ConfigureServices(services => services.AddSingleton<T>());
    }

    /// <summary>
    /// Builds the integration host.
    /// </summary>
    public IntegrationHost Build()
    {
        if (UseBrowserEnvironment)
        {
            throw new InvalidOperationException("Use BuildAsync() for WithBrowserEnvironment().");
        }

        return BuildCore();
    }

    /// <summary>
    /// Builds a host, initializing and owning isolated browser resources when opted in.
    /// Startup cancellation is cooperative; synchronous user configuration cannot be preempted.
    /// </summary>
    public async Task<IntegrationHost> BuildAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!UseBrowserEnvironment)
        {
            return Build();
        }

        var copy = new IntegrationHostBuilder();
        foreach (var configure in _configureServices)
        {
            copy._configureServices.Add(services =>
            {
                var protectedConfiguration = services.Where(BrowserEnvironment.IsProtectedConfiguration).ToArray();
                configure(services);
                if (!protectedConfiguration.SequenceEqual(services.Where(BrowserEnvironment.IsProtectedConfiguration)))
                {
                    throw new InvalidOperationException("Browser environments own server and authentication configuration; do not replace these registrations.");
                }
            });
        }

        copy._configureOptionsCollection.Add(options => options.UseTestAuthentication = false);
        copy._configureOptionsCollection.AddRange(_configureOptionsCollection);
        foreach (var property in Properties)
        {
            copy.Properties.Add(property.Key, property.Value);
        }

        var environment = new BrowserEnvironment();
        IntegrationHost? host = null;
        try
        {
            copy.ConfigureOptions(options =>
            {
                if (options.DataDirectory is not null || options.UseTestAuthentication)
                {
                    throw new InvalidOperationException("Browser environments own storage and require real authentication; do not combine WithTestEnvironment() or test authentication.");
                }
            });
            copy.WithTestEnvironment(environment.Storage);
            await copy.WithIsolatedApplicationStorageAsync(environment.DataDirectory, cancellationToken);
            copy.ConfigureServices(services => environment.ConfigureServices(services, cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
            host = copy.BuildCore(environment);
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

    private IntegrationHost BuildCore(BrowserEnvironment? browserEnvironment = null)
    {
        var options = new IntegrationHostOptions();

        foreach (var configureOptions in _configureOptionsCollection)
        {
            configureOptions(options);
        }

        ArgumentNullException.ThrowIfNull(options.TelemetryEnvironment);
        options.TelemetryEnvironment.ValidateAspireDashboard();
        var properties = new Dictionary<string, object>();

        foreach (var (key, value) in Properties)
        {
            properties[key] = value;
        }

        var hostAccessor = new IntegrationHostAccessor();

        var factory = new WebApplicationFactory<Starlights.Application.Program>()
            .WithWebHostBuilder(builder =>
            {
                // allow separation from Development using appsettings.Integration.json
                builder.UseEnvironment("Integration");

                // custom integration environment configuration
                builder.UseSetting("INTEGRATION_ENVIRONMENT_UNIQUE_NAME", options.UniqueIntegrationIdentifier);

                builder.ConfigureAspireDashboard(options.TelemetryEnvironment);

                // preserve the execution context to ensure that the test server can handle async operations correctly
                if (browserEnvironment is null)
                {
                    builder.UseTestServer(testServerOptions => testServerOptions.PreserveExecutionContext = true);
                }
                else
                {
                    browserEnvironment.ConfigureWebHost(builder);
                }

                // configure additional services for integration tests
                builder.ConfigureTestServices(services =>
                {
                    // Keep host diagnostics local; the production Serilog OTLP sink can spend
                    // several seconds retrying and flushing an unavailable collector on disposal.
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

                    // Wait for hosted services, such as the domain-event poller, to stop and release test-owned
                    // storage before disposal returns; a short timeout abandons them under load and the environment
                    // cleanup then races their open database files.
                    services.Configure<HostOptions>(hostOptions => hostOptions.ShutdownTimeout = TimeSpan.FromSeconds(30));

                    services.AddSingleton(options);
                    services.AddSingleton<BrowserRequestHandler>();

                    // able to listen and wait for domain events
                    services.AddSingleton<EventObserverCollection>();
                    services.AddDomainEventHandlersFrom(options.EventHandlerAssemblies);

                    // auto register all IDriver implementations
                    services.RegisterDrivers(options.DriverAssemblies);

                    services.AddSingleton(
                        _ => hostAccessor.Host ?? throw new InvalidOperationException("IntegrationHost is not initialized."));
                    services.AddSingleton(provider =>
                        (IntegrationHost)provider.GetRequiredService<IIntegrationHost>());

                    foreach (var configureServices in _configureServices)
                    {
                        configureServices(services);
                    }

                    services.ConfigureIntegrationTelemetry(options.TelemetryEnvironment);
                });
            });

        IntegrationHost? host = null;
        try
        {
            browserEnvironment?.ConfigureFactory(factory);
            host = new IntegrationHost(factory, properties, options.UseTestAuthentication, browserEnvironment);
            hostAccessor.Host = host;
            return host;
        }
        catch (Exception setupError)
        {
            if (host is null)
            {
                try
                {
                    factory.Dispose();
                }
                catch (Exception cleanupError) when (browserEnvironment is not null)
                {
                    throw new AggregateException("Browser startup and factory cleanup failed.", setupError, cleanupError);
                }
            }

            throw;
        }
    }

    private sealed class IntegrationHostAccessor
    {
        public IIntegrationHost? Host
        {
            get; set;
        }
    }
}

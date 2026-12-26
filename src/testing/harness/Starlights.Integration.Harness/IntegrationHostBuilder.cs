using Microsoft.Extensions.DependencyInjection;
using Starlights.Integration.Extensions;

namespace Starlights.Integration;

/// <summary>
/// Builder for creating an integration host.
/// </summary>
public class IntegrationHostBuilder
{
    private readonly List<Action<IServiceCollection>> _configureServices = [];
    private readonly List<Action<IntegrationHostOptions>> _configureOptionsCollection = [];
    private bool _waitForAspireBuilder;
    private bool _stopAspireBuilder;
    internal bool UseBrowserEnvironment { get; set; }
    internal IStarlightsApplicationIntegrationHostFactory? ApplicationFactory { get; set; }
    internal IStarlightsAspireAppHostFactory? AspireFactory { get; set; }

    /// <summary>
    /// Gets a collection of custom properties associated with the current instance.
    /// </summary>
    public Dictionary<string, object> Properties { get; } = [];

    /// <summary>Starts an isolated Aspire host with the configured test drivers.</summary>
    public async Task<IIntegrationHost> BuildAspireAsync(CancellationToken cancellationToken = default)
    {
        if (AspireFactory is null)
        {
            throw new InvalidOperationException(
                "No Aspire integration host factory is registered. Call WithStarlightsAspireAppHost() before BuildAspireAsync().");
        }

        var options = BuildOptions();
        return await AspireFactory.StartAsync(
            options,
            _configureServices,
            Properties,
            _waitForAspireBuilder,
            _stopAspireBuilder,
            cancellationToken);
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

    /// <summary>Adds application integration-host factory registration.</summary>
    public IntegrationHostBuilder WithStarlightsApplication(IStarlightsApplicationIntegrationHostFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ApplicationFactory = factory;
        return this;
    }

    /// <summary>Adds Aspire AppHost integration-host factory registration.</summary>
    public IntegrationHostBuilder WithStarlightsAspireAppHost(IStarlightsAspireAppHostFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        AspireFactory = factory;
        return this;
    }

    /// <summary>Adds a configuration action to customize the integration host options.</summary>
    public IntegrationHostBuilder ConfigureOptions(Action<IntegrationHostOptions> options)
    {
        _configureOptionsCollection.Add(options);
        return this;
    }

    /// <summary>Adds application service configuration.</summary>
    public IntegrationHostBuilder ConfigureServices(Action<IServiceCollection> configureServices)
    {
        _configureServices.Add(configureServices);
        return this;
    }

    /// <summary>Adds a driver context to the integration host.</summary>
    public IntegrationHostBuilder RegisterDriverContext<T>() where T : class
    {
        return this.WithDriverAssemblies(typeof(T).Assembly)
            .ConfigureServices(services => services.AddSingleton<T>());
    }

    /// <summary>Builds the integration host.</summary>
    public IntegrationHost Build()
    {
        if (UseBrowserEnvironment)
        {
            throw new InvalidOperationException("Use BuildAsync() for WithBrowserEnvironment().");
        }

        if (ApplicationFactory is null)
        {
            throw new InvalidOperationException(
                "No application integration host factory is registered. Call WithStarlightsApplication() before Build().");
        }

        var options = BuildOptions();
        var host = ApplicationFactory.Build(options, _configureServices, Properties);
        if (host is not IntegrationHost integrationHost)
        {
            throw new InvalidOperationException(
                "The registered Starlights application factory must create an IntegrationHost.");
        }

        return integrationHost;
    }

    /// <summary>
    /// Builds a host, initializing and owning isolated browser resources when opted in.
    /// </summary>
    public async Task<IntegrationHost> BuildAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!UseBrowserEnvironment)
        {
            return Build();
        }

        if (ApplicationFactory is null)
        {
            throw new InvalidOperationException(
                "No application integration host factory is registered. Call WithStarlightsApplication() before BuildAsync().");
        }

        var copy = new IntegrationHostBuilder
        {
            ApplicationFactory = ApplicationFactory,
            AspireFactory = AspireFactory
        };
        foreach (var configure in _configureServices)
        {
            copy._configureServices.Add(configure);
        }

        copy._configureOptionsCollection.Add(options => options.UseTestAuthentication = false);
        copy._configureOptionsCollection.AddRange(_configureOptionsCollection);
        foreach (var property in Properties)
        {
            copy.Properties.Add(property.Key, property.Value);
        }

        var options = copy.BuildOptions();
        var host = await copy.ApplicationFactory.BuildAsync(
            options,
            copy._configureServices,
            copy.Properties,
            cancellationToken);
        if (host is not IntegrationHost integrationHost)
        {
            throw new InvalidOperationException(
                "The registered Starlights application factory must create an IntegrationHost.");
        }

        return integrationHost;
    }

    private IntegrationHostOptions BuildOptions()
    {
        var options = new IntegrationHostOptions();
        foreach (var configureOptions in _configureOptionsCollection)
        {
            configureOptions(options);
        }

        ArgumentNullException.ThrowIfNull(options.TelemetryEnvironment);
        options.TelemetryEnvironment.ValidateAspireDashboard();
        return options;
    }
}

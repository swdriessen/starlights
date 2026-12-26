using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.JavaScript;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Integration.Extensions;

namespace Starlights.Integration;

/// <summary>Owns an isolated Aspire application and its browser test services.</summary>
public sealed class AspireIntegrationHost : IIntegrationHost
{
    private readonly IDistributedApplicationTestingBuilder _builder;
    private readonly DistributedApplication _application;
    private readonly ServiceProvider _services;
    private readonly AspireBrowserEndpoints _endpoints;

    private AspireIntegrationHost(IDistributedApplicationTestingBuilder builder, DistributedApplication application,
        ServiceProvider services, AspireBrowserEndpoints endpoints, Dictionary<string, object> properties)
    {
        _builder = builder;
        _application = application;
        _services = services;
        _endpoints = endpoints;
        Properties = properties;
    }

    /// <inheritdoc />
    public Dictionary<string, object> Properties { get; }

    /// <inheritdoc />
    public IServiceProvider Services => _services;

    /// <inheritdoc />
    public HttpClient CreateClient()
    {
        return new HttpClient { BaseAddress = _endpoints.Gateway };
    }

    internal static async Task<IIntegrationHost> StartAsync(IntegrationHostOptions options,
        IEnumerable<Action<IServiceCollection>> configureServices, IReadOnlyDictionary<string, object> properties,
        bool waitForBuilder, bool stopBuilder,
        CancellationToken cancellationToken)
    {
        if (waitForBuilder && stopBuilder)
        {
            throw new InvalidOperationException("The builder cannot be both required and stopped.");
        }
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(options.TestTimeout);
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Starlights_AppHost>(
            new DistributedApplicationTestingBuilderOptions(), ["--verification"], budget.Token);
        DistributedApplication? application = null;
        ServiceProvider? provider = null;
        try
        {
            builder.Configuration["ASPIRE_INTERACTIVITY_ENABLED"] = "true";
            if (stopBuilder)
            {
                builder.CreateResourceBuilder<JavaScriptAppResource>("app-character-builder").WithExplicitStart();
            }
            application = await builder.BuildAsync(budget.Token);
            await application.StartAsync(budget.Token);
            foreach (var name in new[] { "local-proxy", "backend", "mailpit", "app-account" })
            {
                await application.ResourceNotifications.WaitForResourceHealthyAsync(name, budget.Token);
            }
            if (waitForBuilder)
            {
                await application.ResourceNotifications.WaitForResourceHealthyAsync("app-character-builder", budget.Token);
            }

            var endpoints = new AspireBrowserEndpoints(application.GetEndpoint("local-proxy", "http"),
                application.GetEndpoint("mailpit", "http"));
            var services = new ServiceCollection();
            services.AddSingleton(options);
            services.AddSingleton(endpoints);
            foreach (var configure in configureServices)
            {
                configure(services);
            }
            services.RegisterDrivers(options.DriverAssemblies);
            provider = services.BuildServiceProvider();
            return new AspireIntegrationHost(
                builder,
                application,
                provider,
                endpoints,
                properties.ToDictionary(p => p.Key, p => p.Value));
        }
        catch
        {
            if (provider is not null)
            {
                await provider.DisposeAsync();
            }
            if (application is not null)
            {
                await application.DisposeAsync();
            }
            await builder.DisposeAsync();
            throw;
        }
    }

    /// <summary>Stops only this host's builder resource.</summary>
    public async Task StopBuilderAsync(CancellationToken cancellationToken)
    {
        var commands = _application.Services.GetRequiredService<ResourceCommandService>();
        var result = await commands.ExecuteCommandAsync("app-character-builder", KnownResourceCommands.StopCommand, cancellationToken);
        if (!result.Success)
        {
            throw new InvalidOperationException("The isolated builder resource could not be stopped.");
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _services.DisposeAsync();
        }
        finally
        {
            try
            {
                await _application.DisposeAsync();
            }
            finally
            {
                await _builder.DisposeAsync();
            }
        }
    }
}

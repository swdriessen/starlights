using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Starlights.Platform.Hosting;

public static class HostingExtensions
{
    /// <summary>
    /// Adds the Starlights Platform to the application builder.
    /// </summary>
    public static TBuilder AddStarlightsPlatform<TBuilder>(this TBuilder builder, Action<PlatformBuilderOptions>? optionsAction = null)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        var options = new PlatformBuilderOptions();
        optionsAction?.Invoke(options);

        if (builder.Services.Any(service => service.ServiceType == typeof(PlatformComponentSelection)))
        {
            throw new InvalidOperationException("The platform has already been registered.");
        }

        builder.Services.AddSingleton(new PlatformComponentSelection(options.Components));

        // register the platform services
        var platformBuilder = new PlatformBuilder(builder.Services, options);
        platformBuilder.Properties["IHostApplicationBuilder"] = builder; // store the original builder for now here, probably need to pass this in the platform builder
        platformBuilder.Build();

        return builder;
    }

    /// <summary>
    /// Initializes the Starlights Platform for the host application.
    /// </summary>
    public static THost UseStarlightsPlatform<THost>(this THost host, Action<PlatformHostOptions>? optionsAction = null)
        where THost : IHost
    {
        ArgumentNullException.ThrowIfNull(host);

        var options = new PlatformHostOptions();
        optionsAction?.Invoke(options);

        var platform = new Platform(host, options);

        // configure the application
        host.Services.GetService<PlatformComponentSelection>()?.BeginApplication();
        platform.InvokeApplicationComponents();

        // TODO: initialize modules ?
        foreach (var module in host.Services.GetServices<IPlatformModule>())
        {
            Platform.WriteLine($"initializing module [{module.GetType().FullName}]");
        }

        // visual queue for testing
        Platform.WriteLine("========== Starlights Platform Initialized ==========");

        return host;
    }
}

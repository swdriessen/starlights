using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using OpenTelemetry.Instrumentation.AspNetCore;
using OpenTelemetry.Instrumentation.Http;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.FileManagement.Features;
using Starlights.Modules.Identity.Features;

namespace Starlights.Integration;

/// <summary>
/// Immutable test telemetry settings shared without sharing host-owned providers.
/// </summary>
public sealed class IntegrationTelemetryEnvironment
{
    /// <summary>
    /// Creates an environment with EF instrumentation, console output and Aspire opt-in disabled.
    /// </summary>
    public IntegrationTelemetryEnvironment()
    {
    }

    internal IntegrationTelemetryEnvironment(
        bool useConsoleActivityProcessor,
        bool useConsoleMetricExporter,
        bool useAspireDashboard,
        bool useEntityFrameworkCoreInstrumentation)
    {
        UseConsoleActivityProcessor = useConsoleActivityProcessor;
        UseConsoleMetricExporter = useConsoleMetricExporter;
        UseAspireDashboard = useAspireDashboard;
        UseEntityFrameworkCoreInstrumentation = useEntityFrameworkCoreInstrumentation;
    }

    /// <summary>
    /// Gets whether the host writes safe activity information to the console.
    /// </summary>
    public bool UseConsoleActivityProcessor { get; }

    /// <summary>
    /// Gets whether the host writes approved cumulative revision metrics to the console.
    /// </summary>
    public bool UseConsoleMetricExporter { get; }

    /// <summary>
    /// Gets whether the host exports telemetry to the local Aspire dashboard.
    /// </summary>
    public bool UseAspireDashboard { get; }

    /// <summary>
    /// Gets whether the host retains production tracing, including process-wide EF instrumentation.
    /// </summary>
    public bool UseEntityFrameworkCoreInstrumentation { get; }

    internal TracerProvider CreateTracerProvider(IServiceProvider services)
    {
        var configuration = services.GetRequiredService<IConfiguration>();
        var applicationName = services.GetRequiredService<IHostEnvironment>().ApplicationName;
        var tracing = Sdk.CreateTracerProviderBuilder()
            .ConfigureServices(telemetryServices =>
            {
                telemetryServices.AddSingleton(configuration);
                // The standalone SDK container does not inherit host exporter postconfiguration.
                foreach (var postConfigure in services.GetServices<IPostConfigureOptions<OtlpExporterOptions>>())
                {
                    telemetryServices.AddSingleton(postConfigure);
                }
            })
            .SetResourceBuilder(ResourceBuilder.CreateDefault().AddService(applicationName))
            .AddSource(applicationName, CharactersInstrumentation.ActivitySourceName,
                IdentitySessions.ActivitySource.Name, PrivateFiles.ActivitySource.Name)
            .AddAspNetCoreInstrumentation(options => options.Filter = context =>
                !context.Request.Path.StartsWithSegments("/health")
                && !context.Request.Path.StartsWithSegments("/alive"))
            .AddHttpClientInstrumentation();

        if (UseConsoleActivityProcessor)
        {
            tracing.AddProcessor(new CustomConsoleActivityProcessor());
        }

        if (!string.IsNullOrWhiteSpace(configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            tracing.AddOtlpExporter();
        }

        return tracing.Build();
    }
}

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Starlights.Integration.Extensions;

/// <summary>
/// Applies integration telemetry settings without sharing providers or changing production code.
/// </summary>
public static class IntegrationTelemetryEnvironmentExtensions
{
    private static readonly Uri _aspireDashboardEndpoint = new("http://localhost:4317");
    private static readonly string[] _signalExporterSettings =
    [
        "OTEL_EXPORTER_OTLP_TRACES_ENDPOINT",
        "OTEL_EXPORTER_OTLP_TRACES_PROTOCOL",
        "OTEL_EXPORTER_OTLP_METRICS_ENDPOINT",
        "OTEL_EXPORTER_OTLP_METRICS_PROTOCOL",
        "OTEL_EXPORTER_OTLP_LOGS_ENDPOINT",
        "OTEL_EXPORTER_OTLP_LOGS_PROTOCOL"
    ];

    /// <summary>
    /// Applies telemetry settings to test services before application startup.
    /// Configure the dashboard endpoint on the web host before production registration when enabled.
    /// </summary>
    /// <param name="services">The application's test service collection.</param>
    /// <param name="environment">The immutable test telemetry settings.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection ConfigureIntegrationTelemetry(
        this IServiceCollection services,
        IntegrationTelemetryEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(environment);
        if (services.Any(service => service.ServiceType == typeof(IntegrationTelemetryEnvironment)))
        {
            throw new InvalidOperationException(
                "Integration telemetry is already configured. Select one environment through WithTelemetryEnvironment.");
        }

        environment.ValidateAspireDashboard();
        services.AddSingleton(environment);
        services.ConfigureAspireDashboard(environment);

        if (environment.UseEntityFrameworkCoreInstrumentation)
        {
            if (environment.UseConsoleActivityProcessor)
            {
                services.AddOpenTelemetry()
                    .WithTracing(tracing => tracing.AddProcessor<CustomConsoleActivityProcessor>());
            }
        }
        else
        {
            services.RemoveAll<TracerProvider>();
            services.AddSingleton<TracerProvider>(environment.CreateTracerProvider);
        }

        if (environment.UseConsoleMetricExporter)
        {
            services.AddOpenTelemetry()
                .WithMetrics(metrics => metrics.AddReader(new PeriodicExportingMetricReader(
                    new CustomConsoleMetricExporter(), exportIntervalMilliseconds: 1000)
                {
                    TemporalityPreference = MetricReaderTemporalityPreference.Cumulative
                }));
        }

        return services;
    }

    internal static void ValidateAspireDashboard(this IntegrationTelemetryEnvironment options)
    {
        if (options.UseAspireDashboard)
        {
            foreach (var setting in _signalExporterSettings)
            {
                if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(setting)))
                {
                    throw new InvalidOperationException(
                        $"Remove {setting} from the test process environment before using telemetry WithAspireDashboard.");
                }
            }
        }
    }

    internal static void ConfigureAspireDashboard(this IWebHostBuilder builder, IntegrationTelemetryEnvironment options)
    {
        if (options.UseAspireDashboard)
        {
            builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", _aspireDashboardEndpoint.ToString());
        }
    }

    internal static void ConfigureAspireDashboard(this IServiceCollection services, IntegrationTelemetryEnvironment options)
    {
        if (options.UseAspireDashboard)
        {
            services.PostConfigureAll<OtlpExporterOptions>(exporter =>
            {
                exporter.Endpoint = _aspireDashboardEndpoint;
                exporter.Protocol = OtlpExportProtocol.Grpc;
            });
        }
    }
}

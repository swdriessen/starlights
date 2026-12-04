using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;

namespace Starlights.Integration.Extensions;

public static partial class IntegrationHostBuilderExtensions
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
    /// Exports application telemetry to the local standalone Aspire dashboard over OTLP/gRPC.
    /// </summary>
    /// <param name="builder">The integration host builder.</param>
    /// <returns>The configured builder.</returns>
    public static IntegrationHostBuilder WithAspireDashboard(this IntegrationHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.ConfigureOptions(options => options.UseAspireDashboard = true);
    }

    internal static void ValidateAspireDashboard(this IntegrationHostOptions options)
    {
        if (options.UseAspireDashboard)
        {
            foreach (var setting in _signalExporterSettings)
            {
                if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(setting)))
                {
                    throw new InvalidOperationException(
                        $"Remove {setting} from the test process environment before using WithAspireDashboard.");
                }
            }
        }
    }

    internal static void ConfigureAspireDashboard(this IWebHostBuilder builder, IntegrationHostOptions options)
    {
        if (options.UseAspireDashboard)
        {
            builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", _aspireDashboardEndpoint.ToString());
        }
    }

    internal static void ConfigureAspireDashboard(this IServiceCollection services, IntegrationHostOptions options)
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

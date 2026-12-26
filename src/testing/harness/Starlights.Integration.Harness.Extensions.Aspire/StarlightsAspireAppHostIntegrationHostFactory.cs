using Microsoft.Extensions.DependencyInjection;

namespace Starlights.Integration;

/// <summary>
/// Starts Starlights Aspire AppHost integration hosts.
/// </summary>
public sealed class StarlightsAspireAppHostIntegrationHostFactory : IStarlightsAspireAppHostFactory
{
    /// <inheritdoc />
    public Task<IIntegrationHost> StartAsync(
        IntegrationHostOptions options,
        IReadOnlyList<Action<IServiceCollection>> configureServices,
        IReadOnlyDictionary<string, object> properties,
        bool waitForBuilder,
        bool stopBuilder,
        CancellationToken cancellationToken)
    {
        return AspireIntegrationHost.StartAsync(
            options,
            configureServices,
            properties,
            waitForBuilder,
            stopBuilder,
            cancellationToken);
    }
}

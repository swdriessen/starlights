using Microsoft.Extensions.DependencyInjection;

namespace Starlights.Integration;

/// <summary>
/// Starts an Aspire AppHost integration host for a core integration host builder.
/// </summary>
public interface IStarlightsAspireAppHostFactory
{
    /// <summary>Starts the Aspire AppHost integration host.</summary>
    Task<IIntegrationHost> StartAsync(
        IntegrationHostOptions options,
        IReadOnlyList<Action<IServiceCollection>> configureServices,
        IReadOnlyDictionary<string, object> properties,
        bool waitForBuilder,
        bool stopBuilder,
        CancellationToken cancellationToken);
}

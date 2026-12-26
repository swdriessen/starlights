using Microsoft.Extensions.DependencyInjection;

namespace Starlights.Integration;

/// <summary>
/// Creates Starlights application integration hosts for a core integration host builder.
/// </summary>
public interface IStarlightsApplicationIntegrationHostFactory
{
    /// <summary>Creates an application integration host.</summary>
    IIntegrationHost Build(
        IntegrationHostOptions options,
        IReadOnlyList<Action<IServiceCollection>> configureServices,
        IReadOnlyDictionary<string, object> properties);

    /// <summary>Creates an application integration host with browser setup.</summary>
    Task<IIntegrationHost> BuildAsync(
        IntegrationHostOptions options,
        IReadOnlyList<Action<IServiceCollection>> configureServices,
        IReadOnlyDictionary<string, object> properties,
        CancellationToken cancellationToken);
}

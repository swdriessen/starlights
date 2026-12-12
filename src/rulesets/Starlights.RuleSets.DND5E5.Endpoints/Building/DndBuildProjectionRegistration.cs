using Microsoft.Extensions.DependencyInjection;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Building;

/// <summary>
/// Registers the DND implementation of the neutral Character build projection.
/// </summary>
public static class DndBuildProjectionRegistration
{
    /// <summary>
    /// Adds the projection without registering an advancement content binding.
    /// </summary>
    public static void AddDndBuildProjection(this IServiceCollection services)
    {
        if (services.Any(service => service.ServiceType == typeof(RegistrationMarker)))
        {
            throw new InvalidOperationException("The DND build projection is already registered.");
        }

        services.AddSingleton(new RegistrationMarker());
        services.AddSingleton<ICharacterBuildPolicyResolver, DndBuildPolicyResolver>();
        services.AddSingleton<DndAuthoredCapabilityDiscovery>();
        services.AddSingleton<ICharacterCapabilityDiscovery>(provider =>
            provider.GetRequiredService<DndAuthoredCapabilityDiscovery>());
        services.AddSingleton<ICharacterBuildSnapshotProjector, DndCharacterBuildSnapshotProjector>();
        services.AddSingleton<ICharacterSheetCalculation, DndCharacterSheetCalculation>();
    }

    private sealed class RegistrationMarker;
}

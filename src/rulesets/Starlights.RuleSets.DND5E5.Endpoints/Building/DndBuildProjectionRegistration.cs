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
        services.AddSingleton<ICharacterBuildPolicyResolver, DndBuildPolicyResolver>();
        services.AddSingleton<DndAuthoredCapabilityDiscovery>();
        services.AddSingleton<ICharacterCapabilityDiscovery>(provider =>
            provider.GetRequiredService<DndAuthoredCapabilityDiscovery>());
        services.AddSingleton<ICharacterBuildSnapshotProjector, DndCharacterBuildSnapshotProjector>();
        services.AddSingleton<ICharacterSheetCalculation, DndCharacterSheetCalculation>();
    }
}

using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

/// <summary>Configures historical omission of successor-only DND projection members.</summary>
public static class DndWeaponJsonConfiguration
{
    /// <summary>Preserves typed OpenAPI metadata while omitting weapon fields on old pins.</summary>
    public static IServiceCollection AddDndWeaponJson(this IServiceCollection services)
    {
        services.ConfigureHttpJsonOptions(options =>
        {
            var resolver = new DefaultJsonTypeInfoResolver();
            resolver.Modifiers.Add(type =>
            {
                if (type.Type != typeof(DndPartialResults))
                {
                    return;
                }

                foreach (var property in type.Properties.Where(property =>
                    property.Name is "weaponAttacks" or "handIntents" or "wieldOffers"))
                {
                    property.ShouldSerialize = (instance, _) => ((DndPartialResults)instance).IncludeWeaponFields;
                }
                var senses = type.Properties.Single(property => property.Name == "featSenses");
                senses.ShouldSerialize = (instance, _) => ((DndPartialResults)instance).IncludeFeatSenseFields;
            });
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, resolver);
        });
        return services;
    }
}

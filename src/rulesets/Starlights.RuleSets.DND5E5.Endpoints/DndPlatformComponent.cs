using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Platform.Hosting;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;
using Starlights.RuleSets.DND5E5.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.RuleSets.DND5E5.Endpoints;

/// <summary>
/// Configures DND5E5 services and endpoints using host-provided authored capability keys.
/// </summary>
public sealed class DndPlatformComponent : IExplicitPlatformComponent
{
    /// <inheritdoc />
    public int RegistrationOrder => 1030;

    /// <inheritdoc />
    public void ConfigureServices(IHostApplicationBuilder builder)
    {
        var services = builder.Services;
        if (services.Any(service => service.ServiceType == typeof(RegistrationMarker)))
        {
            throw new InvalidOperationException("The DND5E5 platform component is already registered.");
        }

        services.AddSingleton(new RegistrationMarker());
        services.AddSingleton<ICharacterRuleset>(provider =>
            new Ruleset(provider.GetRequiredService<AuthoredCapabilityKeys>()));
        services.AddSingleton<IHitPointDieRoller, HitPointDieRoller>();
        services.AddSingleton(DndMechanicRegistry.CreateDefault());
        services.AddSingleton<IRulesetContentInterpreter<ContentPack>, ContentPackInterpreter>();
        services.AddSingleton<IRulesetContentRegistration>(provider =>
            provider.GetRequiredService<IRulesetContentInterpreter<ContentPack>>());
        services.AddSingleton<CharacterContentRegistration, CharacterContentRegistration<ContentPack>>();
        services.AddDndBuildProjection();
        services.Configure<OpenApiOptions>("v1", options =>
            options.AddSchemaTransformer<AuthoredAdvancementOpenApiSchemaTransformer>());
        services.AddAuthoredAdvancementOptions();
    }

    /// <inheritdoc />
    public void UseComponent(IHost host)
    {
        if (host is not WebApplication app)
        {
            throw new InvalidOperationException("DND5E5 endpoints require a WebApplication host.");
        }

        app.Use(async (_, next) =>
        {
            using var viewCache = BuildViewRequestCache.Begin();
            await next();
        });

        app.MapAuthoredAdvancement();
        app.MapNumericFeatDecisions();
        app.MapAuthoredWeapons();
    }

    private sealed class RegistrationMarker;
}

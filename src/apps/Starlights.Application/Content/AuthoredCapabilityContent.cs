using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Application.Content;

/// <summary>
/// Host-owned immutable declaration and registration of required authored capabilities.
/// </summary>
internal static class AuthoredCapabilityContent
{
    private static readonly CharacterCapabilityKey _authoredFighterWeaponsKey = new(
        "DND5E5", "srd-5.2.1-fighter-authored", "1.9.0", "srd521:character:authored-fighter",
        "character-advancement", 2);

    private static readonly IReadOnlyList<CharacterCapabilityKey> _requiredKeys = Array.AsReadOnly(
        [_authoredFighterWeaponsKey]);

    private static RequiredCapabilityDescriptor AuthoredFighterWeaponsBinding => Binding(
        _authoredFighterWeaponsKey, "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.9.0.json",
        "9CA262BE47CF7A3FF204C87BA22DEBC315B1C22A5DD5EBEAD7AD4761637BD085");

    private static IReadOnlyList<RequiredCapabilityDescriptor> RequiredBindings => Array.AsReadOnly(
        [AuthoredFighterWeaponsBinding]);

    internal static void AddTo(IServiceCollection services)
    {
        // Independently replaceable host declarations; neither is derived from catalog bytes.
        services.TryAddSingleton(new RequiredAuthoredCapabilityKeys(_requiredKeys));
        services.TryAddSingleton(new AuthoredCapabilityDeclarations(RequiredBindings));
        services.TryAddSingleton(services =>
        {
            var keys = services.GetRequiredService<RequiredAuthoredCapabilityKeys>().Keys;
            return new AuthoredCapabilityManifest(keys,
                services.GetRequiredService<AuthoredCapabilityDeclarations>().Bindings,
                services.GetRequiredService<ContentPackReader>(),
                services.GetRequiredService<IRulesetContentInterpreter<ContentPack>>());
        });
        services.TryAddSingleton<AuthoredCapabilityProviderFactory>();
        services.TryAddSingleton(services =>
        {
            var advertisements = services.GetServices<CapabilityAdvertisement>();
            var providers = services.GetServices<ICharacterCapabilityProvider>();
            if (services.GetRequiredService<AuthoredCapabilityManifest>().Bindings.Count == 0)
            {
                return new CharacterCapabilityRegistry(advertisements, providers);
            }
            var authored = services.GetRequiredService<AuthoredCapabilityProviderFactory>().Create();
            return new CharacterCapabilityRegistry(advertisements.Concat(authored.Advertisements),
                providers.Concat(authored.Providers));
        });
        services.AddSingleton<IPersistedCompositionContentValidatorResolver>(services =>
            services.GetRequiredService<CharacterCapabilityRegistry>());
        services.AddSingleton<ICharacterCompositionReconcilerResolver>(services =>
            services.GetRequiredService<CharacterCapabilityRegistry>());
        services.AddSingleton<IHostedService, CharacterCapabilityStartupValidator>();
    }

    internal static void RemoveForTestOnlyRulesetHost(IServiceCollection services)
    {
        services.RemoveAll<RequiredCapabilityDescriptor>();
        services.RemoveAll<CapabilityAdvertisement>();
        services.RemoveAll<ICharacterCapabilityProvider>();
        services.RemoveAll<CharacterCapabilityRegistry>();
        services.RemoveAll<IPersistedCompositionContentValidatorResolver>();
        services.RemoveAll<ICharacterCompositionReconcilerResolver>();
        services.RemoveAll<RequiredAuthoredCapabilityKeys>();
        services.RemoveAll<AuthoredCapabilityDeclarations>();
        services.RemoveAll<AuthoredCapabilityManifest>();
        services.RemoveAll<AuthoredCapabilityProviderFactory>();
        for (var index = services.Count - 1; index >= 0; index--)
        {
            var descriptor = services[index];
            if (descriptor.ServiceType == typeof(IHostedService)
                && descriptor.ImplementationType == typeof(CharacterCapabilityStartupValidator))
            {
                services.RemoveAt(index);
            }
        }
    }

    private static RequiredCapabilityDescriptor Binding(CharacterCapabilityKey key, string resource, string digest)
    {
        return new(key, resource, typeof(Ruleset).Assembly, digest,
            typeof(ContentPackInterpreter), typeof(CharacterComposition),
            typeof(AuthoredAdvancementCapabilityProvider), AuthoredAdvancementCapabilityProvider.AuthoredAdapterId);
    }
}

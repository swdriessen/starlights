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
/// Host-owned immutable declaration and registration of the required F05 capability.
/// </summary>
internal static class F05CharacterAdvancementContent
{
    internal const string RulesetId = "DND5E5";

    internal const string PackId = "srd-5.2.1-f05";

    internal const string PackVersion = "1.0.0";

    internal const string CharacterElementId = "srd521:character:default";

    internal const string ResourceName =
        "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05.json";

    internal const string ExpectedRawPackSha256 =
        "0739FCA0A30F7D2051252E102D0EEFE786D4A1E15920F5AA56E647CACC7F380D";

    internal const string SuccessorPackVersion = "1.1.0";

    internal const string SuccessorResourceName =
        "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.1.0.json";

    internal const string SuccessorExpectedRawPackSha256 =
        "F71B71F81E55BE47B72C326DC2AFC2176563427EF26507E91A5E1F91418FD1A4";

    internal const string WeaponPackVersion = "1.2.0";
    internal const string WeaponResourceName =
        "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.2.0.json";
    internal const string WeaponExpectedRawPackSha256 =
        "565BA5627FAA8B1F107E82B9882A230DE18AE9031BCAFBD65C03EBF667F82E04";

    internal const string FighterSuccessorPackVersion = "1.3.0";
    internal const string FighterSuccessorResourceName =
        "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.3.0.json";
    internal const string FighterSuccessorExpectedRawPackSha256 =
        "5ABCD0A39402AFCF3E96C0F7F76EFB89BCA254D7D9F87F594DA951BB91259E59";

    internal const string CapabilityId = "character-advancement";

    internal const int ContractVersion = 1;

    internal const string AdapterId = CharacterAdvancementCapabilityProvider.F05AdapterId;

    internal static readonly CharacterCapabilityKey Key = new(
        RulesetId, PackId, PackVersion, CharacterElementId, CapabilityId, ContractVersion);

    internal static readonly CharacterCapabilityKey SuccessorKey = new(
        RulesetId, PackId, SuccessorPackVersion, CharacterElementId, CapabilityId, ContractVersion);

    internal static readonly CharacterCapabilityKey WeaponKey = new(
        RulesetId, PackId, WeaponPackVersion, CharacterElementId, CapabilityId, ContractVersion);

    internal static readonly CharacterCapabilityKey FighterSuccessorKey = new(
        RulesetId, PackId, FighterSuccessorPackVersion, CharacterElementId, CapabilityId, ContractVersion);

    internal static RequiredCapabilityDescriptor RequiredBinding => new(
        Key,
        ResourceName,
        typeof(Ruleset).Assembly,
        ExpectedRawPackSha256,
        typeof(ContentPackInterpreter),
        typeof(CharacterComposition),
        typeof(CharacterAdvancementCapabilityProvider),
        AdapterId);

    internal static CapabilityAdvertisement Advertisement => new(
        Key,
        ExpectedRawPackSha256,
        typeof(ContentPackInterpreter),
        typeof(CharacterComposition),
        AdapterId);

    internal static RequiredCapabilityDescriptor SuccessorRequiredBinding => new(
        SuccessorKey, SuccessorResourceName, typeof(Ruleset).Assembly, SuccessorExpectedRawPackSha256,
        typeof(ContentPackInterpreter), typeof(CharacterComposition), typeof(CharacterAdvancementCapabilityProvider), AdapterId);

    internal static CapabilityAdvertisement SuccessorAdvertisement => new(
        SuccessorKey, SuccessorExpectedRawPackSha256, typeof(ContentPackInterpreter), typeof(CharacterComposition), AdapterId);

    internal static RequiredCapabilityDescriptor WeaponRequiredBinding => new(
        WeaponKey, WeaponResourceName, typeof(Ruleset).Assembly, WeaponExpectedRawPackSha256,
        typeof(ContentPackInterpreter), typeof(CharacterComposition), typeof(CharacterAdvancementCapabilityProvider), AdapterId);

    internal static CapabilityAdvertisement WeaponAdvertisement => new(
        WeaponKey, WeaponExpectedRawPackSha256, typeof(ContentPackInterpreter), typeof(CharacterComposition), AdapterId);

    internal static RequiredCapabilityDescriptor FighterSuccessorRequiredBinding => new(
        FighterSuccessorKey, FighterSuccessorResourceName, typeof(Ruleset).Assembly, FighterSuccessorExpectedRawPackSha256,
        typeof(ContentPackInterpreter), typeof(CharacterComposition), typeof(CharacterAdvancementCapabilityProvider), AdapterId);

    internal static CapabilityAdvertisement FighterSuccessorAdvertisement => new(
        FighterSuccessorKey, FighterSuccessorExpectedRawPackSha256, typeof(ContentPackInterpreter), typeof(CharacterComposition), AdapterId);

    internal static void AddTo(IServiceCollection services)
    {
        services.AddSingleton(RequiredBinding);
        services.AddSingleton(SuccessorRequiredBinding);
        services.AddSingleton(WeaponRequiredBinding);
        services.AddSingleton(FighterSuccessorRequiredBinding);
        services.AddSingleton(Advertisement);
        services.AddSingleton(SuccessorAdvertisement);
        services.AddSingleton(WeaponAdvertisement);
        services.AddSingleton(FighterSuccessorAdvertisement);
        services.TryAddSingleton<CharacterCapabilityRegistry>();
        services.AddSingleton<IPersistedCompositionContentValidatorResolver>(services =>
            services.GetRequiredService<CharacterCapabilityRegistry>());
        services.AddSingleton<ICharacterCompositionReconcilerResolver>(services =>
            services.GetRequiredService<CharacterCapabilityRegistry>());
        services.AddSingleton<IHostedService, CharacterCapabilityStartupValidator>();
        services.AddSingleton<ICharacterCapabilityProvider>(services => CreateProvider(services, Key));
        services.AddSingleton<ICharacterCapabilityProvider>(services => CreateProvider(services, SuccessorKey));
        services.AddSingleton<ICharacterCapabilityProvider>(services => CreateProvider(services, WeaponKey));
        services.AddSingleton<ICharacterCapabilityProvider>(services => CreateProvider(services, FighterSuccessorKey));
    }

    internal static void RemoveForTestOnlyRulesetHost(IServiceCollection services)
    {
        services.RemoveAll<RequiredCapabilityDescriptor>();
        services.RemoveAll<CapabilityAdvertisement>();
        services.RemoveAll<ICharacterCapabilityProvider>();
        services.RemoveAll<CharacterCapabilityRegistry>();
        services.RemoveAll<IPersistedCompositionContentValidatorResolver>();
        services.RemoveAll<ICharacterCompositionReconcilerResolver>();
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

    private static ICharacterCapabilityProvider CreateProvider(IServiceProvider services, CharacterCapabilityKey key)
    {
        var descriptor = services.GetServices<RequiredCapabilityDescriptor>().Single(descriptor => descriptor.Key == key);
        using var stream = descriptor.ResourceAssembly.GetManifestResourceStream(descriptor.ResourceName)
            ?? throw new InvalidOperationException("The required F05 Character content resource is missing.");
        var document = services.GetRequiredService<ContentPackReader>().Read(stream);
        var interpreter = services.GetRequiredService<IRulesetContentInterpreter<ContentPack>>();
        var content = interpreter.Interpret(document);
        if (!content.Elements.TryGetValue("srd521:class:fighter", out var fighter)
            || fighter.Property<FighterAdvancementProperty>() is not { } advancement)
        {
            throw new InvalidOperationException("The required F05 Fighter advancement declaration is missing.");
        }

        return new CharacterAdvancementCapabilityProvider(
            descriptor.Key, descriptor.ExpectedRawPackSha256, advancement, content);
    }
}

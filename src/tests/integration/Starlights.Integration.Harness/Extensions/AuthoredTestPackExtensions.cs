using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Application.Content;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Integration.Extensions;

/// <summary>Registers the isolated, synthetic authored progression fixture.</summary>
public static class AuthoredTestPackExtensions
{
    /// <summary>Opts an isolated test host into the unregistered weapon candidate.</summary>
    public static IntegrationHostBuilder WithAuthoredWeaponCandidate(this IntegrationHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var binding = new CharacterContentBinding(
            "srd-5.2.1-fighter-authored", "1.8.0", "srd521:character:authored-fighter");
        var key = new CharacterCapabilityKey("DND5E5", binding.PackId, binding.PackVersion,
            binding.CharacterElementId, "character-advancement", 2);
        var descriptor = new RequiredCapabilityDescriptor(key,
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json",
            typeof(Ruleset).Assembly, "3281420A7B3F4AB36334D3474F88143CD0A83E4AB9FBFE67E889284EFFE7FEFD",
            typeof(ContentPackInterpreter), typeof(CharacterComposition), typeof(AuthoredAdvancementCapabilityProvider),
            AuthoredAdvancementCapabilityProvider.AuthoredAdapterId);
        return builder.ConfigureServices(services =>
        {
            services.RemoveAll<RequiredAuthoredCapabilityKeys>();
            services.RemoveAll<AuthoredCapabilityDeclarations>();
            services.AddSingleton(new RequiredAuthoredCapabilityKeys([key]));
            services.AddSingleton(new AuthoredCapabilityDeclarations([descriptor]));
        });
    }

    /// <summary>The independently declared digest of the immutable fixture bytes.</summary>
    public const string ExpectedSha256 = "C7637C8CE59671DE93FB9398FB2FB7786774A98FA67A465BB6AF02E82D99D80D";
    /// <summary>The exact fixture Character binding.</summary>
    public static CharacterContentBinding Content => new("test-authored-us02b", "1.0.0", "test:character:authored");
    /// <summary>The independent third-class fixture binding.</summary>
    public static CharacterContentBinding ThirdClassContent => new("test-authored-us02b-third", "1.0.0", "test:character:third");
    /// <summary>The isolated same-display-ID owner collision fixture binding.</summary>
    public static CharacterContentBinding OwnerCollisionContent => new("test-authored-owner-collision", "1.0.0", "test:character:collision");

    /// <summary>The isolated conditional direct-Grant fixture binding.</summary>
    public static CharacterContentBinding ConditionalGrantContent => new("test-authored-conditional-grant", "1.0.0", "test:character:conditional");

    /// <summary>Opts this test host into the separate conditional direct-Grant fixture.</summary>
    public static IntegrationHostBuilder WithAuthoredConditionalGrantTestPack(this IntegrationHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var binding = ConditionalGrantContent;
        var key = new CharacterCapabilityKey("DND5E5", binding.PackId, binding.PackVersion,
            binding.CharacterElementId, "character-advancement", 2);
        var descriptor = new RequiredCapabilityDescriptor(key, "Starlights.Integration.Fixtures.us02b-conditional-grant.json",
            typeof(AuthoredTestPackExtensions).Assembly, "7461C877544271F6AD727C050C7D02318A5C97228D41960886812E09585FEF53",
            typeof(ContentPackInterpreter), typeof(CharacterComposition), typeof(AuthoredAdvancementCapabilityProvider),
            AuthoredAdvancementCapabilityProvider.AuthoredAdapterId);
        return builder.ConfigureServices(services =>
        {
            services.RemoveAll<RequiredAuthoredCapabilityKeys>();
            services.RemoveAll<AuthoredCapabilityDeclarations>();
            services.AddSingleton(new RequiredAuthoredCapabilityKeys([key]));
            services.AddSingleton(new AuthoredCapabilityDeclarations([descriptor]));
        });
    }

    /// <summary>Opts this test host into the separate owner-collision fixture.</summary>
    public static IntegrationHostBuilder WithAuthoredOwnerCollisionTestPack(this IntegrationHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var binding = OwnerCollisionContent;
        var key = new CharacterCapabilityKey("DND5E5", binding.PackId, binding.PackVersion,
            binding.CharacterElementId, "character-advancement", 2);
        var descriptor = new RequiredCapabilityDescriptor(key, "Starlights.Integration.Fixtures.us02b-owner-collision.json",
            typeof(AuthoredTestPackExtensions).Assembly, "6E02249ABAB2EDFEFD70802B95C5C298F77F158F60F69FAB3A8D27EBF2A563EC",
            typeof(ContentPackInterpreter), typeof(CharacterComposition), typeof(AuthoredAdvancementCapabilityProvider),
            AuthoredAdvancementCapabilityProvider.AuthoredAdapterId);
        return builder.ConfigureServices(services =>
        {
            services.RemoveAll<RequiredAuthoredCapabilityKeys>();
            services.RemoveAll<AuthoredCapabilityDeclarations>();
            services.AddSingleton(new RequiredAuthoredCapabilityKeys([key]));
            services.AddSingleton(new AuthoredCapabilityDeclarations([descriptor]));
        });
    }

    /// <summary>Opts this test host into the independently declared authored binding.</summary>
    public static IntegrationHostBuilder WithAuthoredProgressionTestPack(this IntegrationHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var key = new CharacterCapabilityKey("DND5E5", Content.PackId, Content.PackVersion,
            Content.CharacterElementId, "character-advancement", 2);
        var descriptor = new RequiredCapabilityDescriptor(key, "Starlights.Integration.Fixtures.us02b-authored.json",
            typeof(AuthoredTestPackExtensions).Assembly, ExpectedSha256, typeof(ContentPackInterpreter),
            typeof(CharacterComposition), typeof(AuthoredAdvancementCapabilityProvider),
            AuthoredAdvancementCapabilityProvider.AuthoredAdapterId);
        return builder.ConfigureServices(services =>
        {
            services.RemoveAll<RequiredAuthoredCapabilityKeys>();
            services.RemoveAll<AuthoredCapabilityDeclarations>();
            services.AddSingleton(new RequiredAuthoredCapabilityKeys([key]));
            services.AddSingleton(new AuthoredCapabilityDeclarations([descriptor]));
        });
    }

    /// <summary>Opts this test host into the separate three-class fixture.</summary>
    public static IntegrationHostBuilder WithThirdAuthoredClassTestPack(this IntegrationHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var binding = ThirdClassContent;
        var key = new CharacterCapabilityKey("DND5E5", binding.PackId, binding.PackVersion,
            binding.CharacterElementId, "character-advancement", 2);
        var descriptor = new RequiredCapabilityDescriptor(key, "Starlights.Integration.Fixtures.us02b-third-class.json",
            typeof(AuthoredTestPackExtensions).Assembly, "9A7B072F46C26B0727FC01D42360CAEE56CBA894AEF772DD4FD0C1227D86C014",
            typeof(ContentPackInterpreter), typeof(CharacterComposition), typeof(AuthoredAdvancementCapabilityProvider),
            AuthoredAdvancementCapabilityProvider.AuthoredAdapterId);
        return builder.ConfigureServices(services =>
        {
            services.RemoveAll<RequiredAuthoredCapabilityKeys>();
            services.RemoveAll<AuthoredCapabilityDeclarations>();
            services.AddSingleton(new RequiredAuthoredCapabilityKeys([key]));
            services.AddSingleton(new AuthoredCapabilityDeclarations([descriptor]));
        });
    }
}

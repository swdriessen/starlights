using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Starlights.Application;
using Starlights.Application.Content;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;
using Starlights.RuleSets.TEST;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class CapabilityRegistrationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Host_RegistersOnlyExactAuthoredBindingsWithTrustedContextualEvidenceValidators()
    {
        // arrange
        using var host = CreateBuilder().Build();

        // act
        await host.StartAsync(TestContext.CancellationToken);
        var manifest = host.Services.GetRequiredService<AuthoredCapabilityManifest>();
        var registry = host.Services.GetRequiredService<CharacterCapabilityRegistry>();
        var ruleset = host.Services.GetRequiredService<CharacterRulesets>().GetRequired("DND5E5")
            .Should().BeOfType<Ruleset>().Subject;
        var catalog = host.Services.GetRequiredService<CharacterContentCatalog>();
        var resolver = host.Services.GetRequiredService<IPersistedCompositionContentValidatorResolver>();
        var reconcilerResolver = host.Services.GetRequiredService<ICharacterCompositionReconcilerResolver>();

        // assert
        manifest.Bindings.Should().HaveCount(1);
        manifest.Bindings.Select(binding => binding.Key.PackVersion)
            .Should().Equal("1.9.0");
        manifest.Bindings.Select(binding => binding.Key.PackId).Should()
            .OnlyContain(pack => pack == "srd-5.2.1-fighter-authored");
        registry.Keys.Should().BeEquivalentTo(manifest.Keys.Keys);
        ruleset.RequiredValidatorKeys.Should().BeEquivalentTo(manifest.Keys.Keys);
        ruleset.RequiredValidatorKeys.Should().NotContain(key => key.PackId == "srd-5.2.1-f05");
        catalog.AvailableOptions.Should().NotContain(option => option.Content.PackId == "srd-5.2.1-f05");
        resolver.Should().BeSameAs(registry);
        reconcilerResolver.Should().BeSameAs(registry);

        foreach (var binding in manifest.Bindings)
        {
            var provider = registry.GetRequired(binding.Key)
                .Should().BeOfType<AuthoredAdvancementCapabilityProvider>().Subject;
            registry.ResolveRequired(binding.Key, typeof(CharacterComposition)).Should().BeSameAs(provider);
            provider.Key.Should().Be(binding.Key);
            provider.ExpectedRawPackSha256.Should().Be(binding.ExpectedRawPackSha256);
            provider.ValidatedRawPackSha256.Should().Be(binding.ExpectedRawPackSha256);
            provider.InterpreterType.Should().Be(binding.InterpreterType);
            provider.CompositionType.Should().Be(binding.CompositionType);
            provider.AdapterId.Should().Be(AuthoredAdvancementCapabilityProvider.AuthoredAdapterId);
            ruleset.RequiredValidatorFor(binding.Key.Content).Should().Be(binding.Key);
            ruleset.RequiredContextualValidatorFor(binding.Key.Content).Should().Be(binding.Key);
            ruleset.RequiredOperationEvidenceValidatorFor(binding.Key.Content).Should().Be(binding.Key);
            provider.Should().BeAssignableTo<IContextualPersistedCompositionContentValidator>();
            provider.Should().BeAssignableTo<IOperationEvidenceCompositionValidator>();
            catalog.GetContentPackDocument(binding.Key.Content).RawPackSha256
                .Should().Be(binding.ExpectedRawPackSha256);
        }

        await host.StopAsync(TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task Host_RejectsMissingDuplicateMismatchedOrRetiredAuthoredDeclarations()
    {
        // arrange
        async Task AssertRejected(Action<IServiceCollection> change)
        {
            var builder = CreateBuilder();
            change(builder.Services);
            using var host = builder.Build();

            // act
            var start = async () => await host.StartAsync(TestContext.CancellationToken);

            // assert
            await start.Should().ThrowAsync<InvalidOperationException>();
        }

        await AssertRejected(services =>
        {
            var declarations = GetDeclarations(services);
            services.RemoveAll<AuthoredCapabilityDeclarations>();
            services.AddSingleton(new AuthoredCapabilityDeclarations(declarations.Bindings.Skip(1)));
        });
        await AssertRejected(services =>
        {
            var declarations = GetDeclarations(services);
            services.RemoveAll<AuthoredCapabilityDeclarations>();
            services.AddSingleton(new AuthoredCapabilityDeclarations(
                declarations.Bindings.Concat([declarations.Bindings[0]])));
        });
        await AssertRejected(services =>
        {
            var declarations = GetDeclarations(services);
            services.RemoveAll<AuthoredCapabilityDeclarations>();
            services.AddSingleton(new AuthoredCapabilityDeclarations(declarations.Bindings.Select(
                (binding, index) => index == 0
                    ? binding with { ExpectedRawPackSha256 = new string('A', 64) }
                    : binding)));
        });
        await AssertRejected(services =>
        {
            var declarations = GetDeclarations(services);
            services.RemoveAll<AuthoredCapabilityDeclarations>();
            var retired = declarations.Bindings[0] with
            {
                Key = new CharacterCapabilityKey("DND5E5", "srd-5.2.1-f05", "99.0.0",
                    "retired:character:unknown", "character-advancement", 2)
            };
            services.AddSingleton(new AuthoredCapabilityDeclarations(
                [retired, .. declarations.Bindings.Skip(1)]));
        });
    }

    [TestMethod]
    public void Registry_RejectsDuplicateAndInconsistentGenericRegistrationsRegardlessOfOrder()
    {
        // arrange
        var key = TestKey("test-pack", "test:character:one");
        var provider = new TestProvider(key, "A");
        var advertisement = Advertisement(key, "A");

        // act
        foreach (var registrations in new[]
        {
            (new[] { advertisement, advertisement }, new ICharacterCapabilityProvider[] { provider }),
            (new[] { advertisement }, new ICharacterCapabilityProvider[] { provider, provider }),
            (new[] { advertisement with { AdapterId = "wrong" } }, new ICharacterCapabilityProvider[] { provider }),
            (new[] { advertisement with { ExpectedRawPackSha256 = "B" } }, new ICharacterCapabilityProvider[] { provider })
        })
        {
            Action create = () => _ = new CharacterCapabilityRegistry(registrations.Item1, registrations.Item2);

            // assert
            create.Should().Throw<InvalidOperationException>();
        }
    }

    [TestMethod]
    public void Registry_RequiresAnExactAdvertisedProviderAndDigestVerifiedPersistedValidator()
    {
        // arrange
        var key = TestKey("test-pack", "test:character:one");
        var provider = new TestValidator(key, "A", validatedDigest: null);
        var advertisement = Advertisement(key, "A");

        // act
        Action missingProvider = () => _ = new CharacterCapabilityRegistry([advertisement], []);
        Action missingAdvertisement = () => _ = new CharacterCapabilityRegistry([], [provider]);
        var registry = new CharacterCapabilityRegistry([advertisement], [provider]);
        Action unresolved = () => registry.ResolveRequired(key, typeof(CharacterComposition));

        // assert
        missingProvider.Should().Throw<InvalidOperationException>();
        missingAdvertisement.Should().Throw<InvalidOperationException>();
        unresolved.Should().Throw<CompositionContentValidatorConfigurationException>();
    }

    [TestMethod]
    public void Registry_AllowsOrdinaryUnadvertisedBindingsWithoutCapabilityProviders()
    {
        // arrange
        var registry = new CharacterCapabilityRegistry([], []);
        var ordinaryDnd = TestKey("srd-5.2.1", "srd521:character:default", "DND5E5");
        var testContent = TestKey("test-content", "test:character:default");
        var otherContent = TestKey("other-content", "other:character:default", "OTHER");

        // act
        var resolved = new[]
        {
            registry.TryResolve(ordinaryDnd, out _),
            registry.TryResolve(testContent, out _),
            registry.TryResolve(otherContent, out _)
        };

        // assert
        registry.Keys.Should().BeEmpty();
        resolved.Should().Equal(false, false, false);
    }

    private static HostApplicationBuilder CreateBuilder()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Services.AddSingleton<ICharacterRuleset>(services =>
            new Ruleset(services.GetRequiredService<AuthoredCapabilityManifest>().Keys));
        builder.Services.AddSingleton(DndMechanicRegistry.CreateDefault());
        builder.Services.AddSingleton<IRulesetContentInterpreter<ContentPack>, ContentPackInterpreter>();
        builder.Services.AddSingleton<IRulesetContentRegistration>(services =>
            services.GetRequiredService<IRulesetContentInterpreter<ContentPack>>());
        builder.Services.AddSingleton<CharacterContentRegistration, CharacterContentRegistration<ContentPack>>();
        builder.Services.AddSingleton<RulesetContentRegistry>();
        builder.Services.AddSingleton<ContentPackReader>();
        builder.Services.AddSingleton<CharacterRulesets>();
        AuthoredCapabilityContent.AddTo(builder.Services);
        builder.Services.AddSingleton(Program.CreateCharacterContentCatalog);
        return builder;
    }

    private static AuthoredCapabilityDeclarations GetDeclarations(IServiceCollection services)
    {
        return (AuthoredCapabilityDeclarations)services.Single(descriptor =>
            descriptor.ServiceType == typeof(AuthoredCapabilityDeclarations)).ImplementationInstance!;
    }

    private static CharacterCapabilityKey TestKey(string packId, string root, string ruleset = "TEST")
    {
        return new(ruleset, packId, "1.0.0", root, "test-capability", 1);
    }

    private static CapabilityAdvertisement Advertisement(CharacterCapabilityKey key, string digest)
    {
        return new(key, digest, typeof(TestInterpreter), typeof(TestComposition), "test-adapter");
    }

    private sealed class TestComposition : ICharacterComposition
    {
    }

    private sealed class TestInterpreter;

    private class TestProvider(CharacterCapabilityKey key, string digest)
        : ICharacterCapabilityProvider, ICharacterCompositionReconciler
    {
        public CharacterCapabilityKey Key { get; } = key;
        public string ExpectedRawPackSha256 { get; } = digest;
        public Type InterpreterType => typeof(TestInterpreter);
        public Type CompositionType => typeof(TestComposition);
        public string AdapterId => "test-adapter";
        public ICharacterCompositionReconciler Reconciler => this;
        public string RulesetId => Key.RulesetId;
        public CharacterContentBinding Content => Key.Content;

        public ICharacterComposition Reconcile(
            ICharacterComposition before,
            ICharacterComposition candidate,
            CompositionEditContext context)
        {
            return candidate;
        }
    }

    private sealed class TestValidator(CharacterCapabilityKey key, string digest, string? validatedDigest)
        : TestProvider(key, digest), IPersistedCompositionContentValidator
    {
        public string? ValidatedRawPackSha256 { get; } = validatedDigest;

        public void ValidatePersistedComposition(ICharacterComposition composition)
        {
        }
    }
}

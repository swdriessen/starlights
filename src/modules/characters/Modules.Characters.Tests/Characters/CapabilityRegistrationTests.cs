using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Starlights.Application.Content;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class CapabilityRegistrationTests(TestContext testContext)
{
    [TestMethod]
    public async Task Host_StartsWithTheExactF05TypedProviderAndEmbeddedDeclaration()
    {
        foreach (var includeCatalog in new[] { false, true })
        {
            using var host = CreateHost(includeCatalog: includeCatalog);
            if (includeCatalog)
            {
                var catalog = host.Services.GetRequiredService<CharacterContentCatalog>();
                catalog.AvailableOptions.Should().Contain(option =>
                    option.Content == F05CharacterAdvancementContent.Key.Content);
                catalog.AvailableOptions.Should().Contain(option =>
                    option.Content == F05CharacterAdvancementContent.SuccessorKey.Content);
                catalog.Options.Should().Contain(option =>
                    option.Content == F05CharacterAdvancementContent.FighterSuccessorKey.Content);
                catalog.Options.Should().NotContain(option =>
                    option.Content == F05CharacterAdvancementContent.Key.Content);
                catalog.AvailableOptions.Should().Contain(option =>
                    option.Content == F05CharacterAdvancementContent.WeaponKey.Content);
                catalog.AvailableOptions.Should().Contain(option =>
                    option.Content == F05CharacterAdvancementContent.FighterSuccessorKey.Content);
                foreach (var descriptor in new[]
                {
                    F05CharacterAdvancementContent.RequiredBinding, F05CharacterAdvancementContent.SuccessorRequiredBinding,
                    F05CharacterAdvancementContent.WeaponRequiredBinding, F05CharacterAdvancementContent.FighterSuccessorRequiredBinding
                })
                {
                    catalog.GetRequired(descriptor.Key.RulesetId, descriptor.Key.Content).Content.Should().Be(descriptor.Key.Content);
                    catalog.GetContentPackDocument(descriptor.Key.Content).RawPackSha256.Should().Be(descriptor.ExpectedRawPackSha256);
                }
                Action unavailable = () => catalog.GetRequired("DND5E5",
                    new("srd-5.2.1-f05", "1.4.0", "srd521:character:default"));
                unavailable.Should().Throw<InvalidOperationException>();
            }

            await host.StartAsync(testContext.CancellationToken);

            var registry = host.Services.GetRequiredService<CharacterCapabilityRegistry>();
            var fighterSuccessorProvider = registry.GetRequired(F05CharacterAdvancementContent.FighterSuccessorKey)
                .Should().BeOfType<CharacterAdvancementCapabilityProvider>().Subject;
            fighterSuccessorProvider.ExpectedRawPackSha256.Should().Be(F05CharacterAdvancementContent.FighterSuccessorExpectedRawPackSha256);
            fighterSuccessorProvider.ValidatedRawPackSha256.Should().Be(F05CharacterAdvancementContent.FighterSuccessorExpectedRawPackSha256);
            var weaponProvider = registry.GetRequired(F05CharacterAdvancementContent.WeaponKey)
                .Should().BeOfType<CharacterAdvancementCapabilityProvider>().Subject;
            weaponProvider.ExpectedRawPackSha256.Should().Be(F05CharacterAdvancementContent.WeaponExpectedRawPackSha256);
            weaponProvider.ValidatedRawPackSha256.Should().Be(F05CharacterAdvancementContent.WeaponExpectedRawPackSha256);
            using (var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(F05CharacterAdvancementContent.WeaponResourceName))
            {
                stream.Should().NotBeNull();
                var document = host.Services.GetRequiredService<ContentPackReader>().Read(stream!);
                document.RawPackSha256.Should().Be(F05CharacterAdvancementContent.WeaponExpectedRawPackSha256);
                document.Version.Should().Be("1.2.0");
            }
            var successor = registry.GetRequired(F05CharacterAdvancementContent.SuccessorKey)
                .Should().BeOfType<CharacterAdvancementCapabilityProvider>().Subject;
            successor.ExpectedRawPackSha256.Should().Be(F05CharacterAdvancementContent.SuccessorExpectedRawPackSha256);
            successor.ValidatedRawPackSha256.Should().Be(F05CharacterAdvancementContent.SuccessorExpectedRawPackSha256);
            successor.Key.Should().Be(F05CharacterAdvancementContent.SuccessorKey);
            var provider = registry.GetRequired(F05CharacterAdvancementContent.Key)
                .Should().BeOfType<CharacterAdvancementCapabilityProvider>().Subject;
            var resolver = host.Services.GetRequiredService<IPersistedCompositionContentValidatorResolver>();
            resolver.Should().BeSameAs(registry);
            host.Services.GetRequiredService<ICharacterCompositionReconcilerResolver>().Should().BeSameAs(registry);
            var persistedValidator = resolver.ResolveRequired(
                F05CharacterAdvancementContent.Key, typeof(CharacterComposition));
            persistedValidator.Should().BeSameAs(provider);
            var reconciliation = host.Services.GetRequiredService<ICharacterCompositionReconcilerResolver>();
            reconciliation.Resolve("DND5E5", F05CharacterAdvancementContent.Key.Content, typeof(CharacterComposition))
                .Should().BeSameAs(provider);
            reconciliation.Resolve("DND5E5", F05CharacterAdvancementContent.FighterSuccessorKey.Content,
                typeof(CharacterComposition)).Should().BeSameAs(fighterSuccessorProvider);
            reconciliation.Resolve("DND5E5", new("srd-5.2.1", "0.2.0", "srd521:character:default"),
                typeof(CharacterComposition)).Should().BeNull();
            var wrongType = () => reconciliation.Resolve("DND5E5",
                F05CharacterAdvancementContent.Key.Content, typeof(string));
            wrongType.Should().Throw<InvalidOperationException>();
            persistedValidator.ValidatedRawPackSha256.Should()
                .Be(F05CharacterAdvancementContent.ExpectedRawPackSha256);
            provider.Key.Should().Be(F05CharacterAdvancementContent.Key);
            provider.ExpectedRawPackSha256.Should().Be(F05CharacterAdvancementContent.ExpectedRawPackSha256);
            provider.Advancement.ClassLevels.Should().HaveCount(20);
            provider.Advancement.ClassLevels.Select(level => level.Level)
                .Should().Equal(Enumerable.Range(1, 20));
            provider.Advancement.ClassLevels.Where(level => level.AdvancementChoice is not null)
                .Select(level => level.Level).Should().Equal(4, 6, 8, 12, 14, 16, 19);
            provider.Advancement.ClassLevels.Where(level => level.AdvancementChoice is not null)
                .Take(6).Select(level => level.AdvancementChoice!.IncludesEpicBoon)
                .Should().OnlyContain(value => value == null);
            await host.StopAsync(testContext.CancellationToken);
        }
    }

    [TestMethod]
    [DataRow("1.2.0", false)]
    [DataRow("1.3.0", true)]
    public void BuildRules_RequiresReconciliationForFighterSuccessor(string version, bool required)
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            $"Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-{version}.json")!;
        var interpreter = new ContentPackInterpreter();
        var document = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream);
        var binding = new CharacterContentBinding("srd-5.2.1-f05", version, "srd521:character:default");
        var rules = new BuildRules(interpreter.Interpret(document), binding);

        rules.RequiresCompositionReconciliation.Should().Be(required);
    }

    [TestMethod]
    public async Task Host_RejectsMissingAdvertisementAndProviderEvenWhenBothAreAbsent()
    {
        foreach (var includeCatalog in new[] { false, true })
        {
            await StartupFails(services =>
            {
                services.RemoveAll<CapabilityAdvertisement>();
                services.RemoveAll<ICharacterCapabilityProvider>();
            }, includeCatalog);
        }
    }

    [TestMethod]
    public async Task Host_RejectsMissingAdvertisementOrProvider()
    {
        await StartupFails(services => services.RemoveAll<CapabilityAdvertisement>());
        await StartupFails(services => services.RemoveAll<ICharacterCapabilityProvider>());
    }

    [TestMethod]
    public async Task Host_RejectsDuplicateAdvertisementAndDuplicateProvider()
    {
        await StartupFails(services => services.AddSingleton(F05CharacterAdvancementContent.Advertisement));
        await StartupFails(services =>
            services.AddSingleton<ICharacterCapabilityProvider>(FakeProvider(F05CharacterAdvancementContent.Key)));
    }

    [TestMethod]
    public async Task Host_RejectsMissingDuplicateOrMismatchedPersistedValidatorResolverAlias()
    {
        await StartupFails(services =>
            services.RemoveAll<IPersistedCompositionContentValidatorResolver>());
        await StartupFails(services => services.AddSingleton<IPersistedCompositionContentValidatorResolver>(
            new RejectingPersistedCompositionContentValidatorResolver()));
        await StartupFails(services =>
        {
            services.RemoveAll<IPersistedCompositionContentValidatorResolver>();
            services.AddSingleton<IPersistedCompositionContentValidatorResolver>(
                new RejectingPersistedCompositionContentValidatorResolver());
        });
    }

    [TestMethod]
    public async Task Host_RejectsMissingOrDuplicateReconcilerResolverAlias()
    {
        await StartupFails(services => services.RemoveAll<ICharacterCompositionReconcilerResolver>());
        await StartupFails(services => services.AddSingleton<ICharacterCompositionReconcilerResolver>(
            services => services.GetRequiredService<CharacterCapabilityRegistry>()));
    }

    [TestMethod]
    public async Task Host_RejectsProviderRegistrationInEitherOrderInsteadOfSelectingByOrder()
    {
        foreach (var fakeFirst in new[] { true, false })
        {
            await StartupFails(services =>
            {
                var realProvider = services.First(descriptor =>
                    descriptor.ServiceType == typeof(ICharacterCapabilityProvider));
                services.Remove(realProvider);
                var fake = ServiceDescriptor.Singleton<ICharacterCapabilityProvider>(
                    FakeProvider(F05CharacterAdvancementContent.Key));
                if (fakeFirst)
                {
                    services.Add(fake);
                    services.Add(realProvider);
                }
                else
                {
                    services.Add(realProvider);
                    services.Add(fake);
                }
            });
        }
    }

    [TestMethod]
    public async Task Host_RejectsWrongCapabilityMetadata()
    {
        await StartupFails(services => ReplaceDescriptor(services,
            descriptor => descriptor with
            {
                Key = new CharacterCapabilityKey(
                    descriptor.Key.RulesetId,
                    descriptor.Key.PackId,
                    "1.0.1",
                    descriptor.Key.CharacterElementId,
                    descriptor.Key.CapabilityId,
                    descriptor.Key.ContractVersion)
            }));
        await StartupFails(services => ReplaceAdvertisement(services,
            advertisement => advertisement with
            {
                Key = new CharacterCapabilityKey(
                    advertisement.Key.RulesetId,
                    advertisement.Key.PackId,
                    advertisement.Key.PackVersion,
                    advertisement.Key.CharacterElementId,
                    advertisement.Key.CapabilityId,
                    contractVersion: 2)
            }));
        await StartupFails(services => ReplaceAdvertisement(services,
            advertisement => advertisement with { ExpectedRawPackSha256 = "BAD-DIGEST" }));
        await StartupFails(services => ReplaceAdvertisement(services,
            advertisement => advertisement with { InterpreterType = typeof(object) }));
        await StartupFails(services => ReplaceAdvertisement(services,
            advertisement => advertisement with { CompositionType = typeof(object) }));
        await StartupFails(services => ReplaceAdvertisement(services,
            advertisement => advertisement with { AdapterId = "wrong-adapter" }));
    }

    [TestMethod]
    public async Task Host_RejectsSameTypeKeyAndDigestProviderWithAlteredSameCountDeclaration()
    {
        await StartupFails(services =>
        {
            services.RemoveAll<ICharacterCapabilityProvider>();
            var altered = CreateAlteredAdvancement();
            altered.ClassLevels.Should().HaveCount(20);
            altered.Subclasses.Should().HaveCount(1);
            services.AddSingleton<ICharacterCapabilityProvider>(_ =>
                new CharacterAdvancementCapabilityProvider(
                    F05CharacterAdvancementContent.Key,
                    F05CharacterAdvancementContent.ExpectedRawPackSha256,
                    altered,
                    ReadEmbeddedPack()));
        });
    }

    [TestMethod]
    public void Provider_ProgressionSnapshotCannotBeChangedThroughConstructorInputs()
    {
        var parsed = ReadEmbeddedAdvancement();
        var mutableLevels = parsed.ClassLevels.ToList();
        var mutableGrants = parsed.ClassLevels[1].Grants.ToList();
        mutableLevels[1] = parsed.ClassLevels[1] with { Grants = mutableGrants };
        var mutableSubclassLevels = parsed.Subclasses[0].Levels.ToList();
        var mutableSubclassGrants = parsed.Subclasses[0].Levels[0].Grants.ToList();
        mutableSubclassLevels[0] = parsed.Subclasses[0].Levels[0] with { Grants = mutableSubclassGrants };
        var mutableSubclasses = new List<FighterAdvancementProperty.SubclassAdvancementDeclaration>
        {
            parsed.Subclasses[0] with { Levels = mutableSubclassLevels }
        };
        var mutableAbilityChoices = parsed.AbilityScoreImprovement.IncreaseChoices.ToList();
        var input = new FighterAdvancementProperty(
            parsed.HitPointDie,
            parsed.AbilityScoreImprovement with { IncreaseChoices = mutableAbilityChoices },
            mutableLevels,
            mutableSubclasses);
        var provider = new CharacterAdvancementCapabilityProvider(
            F05CharacterAdvancementContent.Key,
            F05CharacterAdvancementContent.ExpectedRawPackSha256,
            input);

        mutableAbilityChoices.Clear();
        mutableGrants.Add("forged:grant");
        mutableLevels[1] = mutableLevels[1] with { SecondWindUses = 99 };
        mutableSubclassGrants.Add("forged:grant");
        mutableSubclassLevels.Clear();
        mutableSubclasses.Clear();

        provider.Advancement.HasSameDeclarationAs(parsed).Should().BeTrue();
        provider.Advancement.ClassLevels[1].Grants.Should().NotContain("forged:grant");
        provider.Advancement.Subclasses.Single().Levels.Should().HaveCount(5);
        provider.Advancement.Subclasses[0].Levels[0].Grants.Should().NotContain("forged:grant");
        var exposedGrants = (IList<string>)provider.Advancement.ClassLevels[1].Grants;
        var mutate = () => exposedGrants.Add("forged:after-startup");
        mutate.Should().Throw<NotSupportedException>();
    }

    [TestMethod]
    public async Task Host_RejectsWrongRequiredDescriptorOrResourceMetadata()
    {
        await StartupFails(services => ReplaceDescriptor(services,
            descriptor => descriptor with { ResourceName = "missing.f05.json" }));
        await StartupFails(services => ReplaceDescriptor(services,
            descriptor => descriptor with { ExpectedRawPackSha256 = "BAD-DIGEST" }));
        await StartupFails(services => ReplaceDescriptor(services,
            descriptor => descriptor with { InterpreterType = typeof(object) }));
        await StartupFails(services => ReplaceDescriptor(services,
            descriptor => descriptor with { CompositionType = typeof(object) }));
        await StartupFails(services => ReplaceDescriptor(services,
            descriptor => descriptor with { ProviderType = typeof(object) }));
        await StartupFails(services => ReplaceDescriptor(services,
            descriptor => descriptor with { AdapterId = "wrong-adapter" }));
    }

    [TestMethod]
    public async Task Host_RejectsMissingDuplicateOrMismatchedSuccessorBinding()
    {
        await StartupFails(services =>
        {
            var successor = services.Single(descriptor =>
                descriptor.ImplementationInstance is RequiredCapabilityDescriptor binding
                && binding.Key == F05CharacterAdvancementContent.SuccessorKey);
            services.Remove(successor);
        });
        await StartupFails(services => services.AddSingleton(F05CharacterAdvancementContent.SuccessorRequiredBinding));
        await StartupFails(services =>
        {
            var successor = services.Single(descriptor =>
                descriptor.ImplementationInstance is RequiredCapabilityDescriptor binding
                && binding.Key == F05CharacterAdvancementContent.SuccessorKey);
            services.Remove(successor);
            services.AddSingleton(F05CharacterAdvancementContent.SuccessorRequiredBinding with
                { ExpectedRawPackSha256 = new string('A', 64) });
        });
        await StartupFails(services => services.AddSingleton(F05CharacterAdvancementContent.SuccessorAdvertisement));
        await StartupFails(services =>
            services.AddSingleton<ICharacterCapabilityProvider>(FakeProvider(F05CharacterAdvancementContent.SuccessorKey)));
    }

    [TestMethod]
    public async Task Host_RejectsMissingDuplicateOrMismatchedFighterSuccessorBinding()
    {
        await StartupFails(services =>
        {
            var registration = services.Single(item =>
                item.ImplementationInstance is RequiredCapabilityDescriptor binding
                && binding.Key == F05CharacterAdvancementContent.FighterSuccessorKey);
            services.Remove(registration);
        });
        await StartupFails(services => services.AddSingleton(F05CharacterAdvancementContent.FighterSuccessorRequiredBinding));
        await StartupFails(services =>
        {
            var registration = services.Single(item =>
                item.ImplementationInstance is RequiredCapabilityDescriptor binding
                && binding.Key == F05CharacterAdvancementContent.FighterSuccessorKey);
            services.Remove(registration);
            services.AddSingleton(F05CharacterAdvancementContent.FighterSuccessorRequiredBinding with
                { ExpectedRawPackSha256 = new string('A', 64) });
        });
        await StartupFails(services => services.AddSingleton(F05CharacterAdvancementContent.FighterSuccessorAdvertisement));
        await StartupFails(services => services.AddSingleton<ICharacterCapabilityProvider>(
            FakeProvider(F05CharacterAdvancementContent.FighterSuccessorKey)));
    }

    [TestMethod]
    public void Ruleset_InitializesExactFactVersionsAndRejectsCrossPinFacts()
    {
        var ruleset = new Ruleset();
        var old = ruleset.Initialize(F05CharacterAdvancementContent.Key.Content);
        var successor = ruleset.Initialize(F05CharacterAdvancementContent.SuccessorKey.Content);
        var weapon = ruleset.Initialize(F05CharacterAdvancementContent.WeaponKey.Content);
        var fighterSuccessor = ruleset.Initialize(F05CharacterAdvancementContent.FighterSuccessorKey.Content);
        BuildRules.Facts(old).Advancement!.Version.Should().Be(1);
        BuildRules.Facts(successor).Advancement!.Version.Should().Be(2);
        BuildRules.Facts(weapon).WieldIntents.Should().BeEmpty();
        BuildRules.Facts(fighterSuccessor).WieldIntents.Should().BeEmpty();
        ruleset.Validate(F05CharacterAdvancementContent.Key.Content, old);
        ruleset.Validate(F05CharacterAdvancementContent.SuccessorKey.Content, successor);
        ruleset.Validate(F05CharacterAdvancementContent.WeaponKey.Content, weapon);
        ruleset.Validate(F05CharacterAdvancementContent.FighterSuccessorKey.Content, fighterSuccessor);
        Action oldWithSuccessor = () => ruleset.Validate(F05CharacterAdvancementContent.Key.Content, successor);
        Action successorWithOld = () => ruleset.Validate(F05CharacterAdvancementContent.SuccessorKey.Content, old);
        oldWithSuccessor.Should().Throw<InvalidSavedBuildCompositionException>();
        successorWithOld.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void Registry_AllowsOrdinaryUnadvertisedBindingsWithoutCapabilityProviders()
    {
        var registry = new CharacterCapabilityRegistry([], []);
        var oldPinKey = new CharacterCapabilityKey(
            "DND5E5", "srd-5.2.1", "0.2.0", "srd521:character:default", "character-advancement", 1);
        var testKey = new CharacterCapabilityKey(
            "TEST", "test-content", "1.0.0", "test:character:default", "character-advancement", 1);
        var nonDndKey = new CharacterCapabilityKey(
            "OTHER", "other-content", "1.0.0", "other:character:default", "character-advancement", 1);

        registry.Keys.Should().BeEmpty();
        registry.TryResolve(oldPinKey, out _).Should().BeFalse();
        registry.TryResolve(testKey, out _).Should().BeFalse();
        registry.TryResolve(nonDndKey, out _).Should().BeFalse();
    }

    [TestMethod]
    public void Registry_RejectsProviderWithoutTheDigestVerifiedPackForPersistedValidation()
    {
        var advancement = ReadEmbeddedAdvancement();
        var provider = new CharacterAdvancementCapabilityProvider(
            F05CharacterAdvancementContent.Key,
            F05CharacterAdvancementContent.ExpectedRawPackSha256,
            advancement);
        var registry = new CharacterCapabilityRegistry(
            [F05CharacterAdvancementContent.Advertisement],
            [provider]);

        var resolve = () => registry.ResolveRequired(
            F05CharacterAdvancementContent.Key, typeof(CharacterComposition));

        resolve.Should().Throw<CompositionContentValidatorConfigurationException>();
    }

    [TestMethod]
    public async Task Provider_ReconcilesInitialFighterSelectionIntoOneStableEntryAndGain()
    {
        using var host = CreateHost();
        await host.StartAsync(testContext.CancellationToken);
        var reconciler = host.Services.GetRequiredService<CharacterCapabilityRegistry>()
            .GetRequired(F05CharacterAdvancementContent.Key).Reconciler;
        var binding = F05CharacterAdvancementContent.Key.Content;
        var rules = new BuildRules(ReadEmbeddedPack(), binding);
        var before = rules.Initialize(binding);
        const string classSelectionId = "srd521:character:default/class";
        var candidate = rules.RecordChoice(before, classSelectionId, ["srd521:class:fighter"]);

        var reconciled = reconciler.Reconcile(
            before, candidate, new CompositionEditContext(CompositionEditKind.Choice, classSelectionId, TestEditAcceptance.Candidate));
        var facts = BuildRules.Facts(reconciled).Advancement!;
        facts.Entries.Should().ContainSingle();
        facts.HitPointGains.Should().ContainSingle();
        facts.HitPointGains[0].EntryId.Should().Be(facts.Entries[0].EntryId);
        var repeated = reconciler.Reconcile(reconciled, reconciled,
            new CompositionEditContext(CompositionEditKind.Choice, classSelectionId, TestEditAcceptance.Candidate));
        BuildRules.Facts(repeated).Advancement.Should().BeEquivalentTo(facts);
        await host.StopAsync(testContext.CancellationToken);
    }

    [TestMethod]
    public async Task Host_RejectsAnUnadvertisedProviderWithAnotherExactKey()
    {
        await StartupFails(services =>
        {
            services.RemoveAll<ICharacterCapabilityProvider>();
            var otherKey = new CharacterCapabilityKey(
                "DND5E5", "srd-5.2.1", "0.2.0", "srd521:character:default", "character-advancement", 1);
            services.AddSingleton<ICharacterCapabilityProvider>(FakeProvider(otherKey));
        });
    }

    private static IHost CreateHost(Action<IServiceCollection>? configure = null, bool includeCatalog = false)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Services.AddSingleton<ICharacterRuleset, Ruleset>();
        builder.Services.AddSingleton<ContentPackInterpreter>();
        builder.Services.AddSingleton<IRulesetContentInterpreter<ContentPack>>(
            services => services.GetRequiredService<ContentPackInterpreter>());
        builder.Services.AddSingleton<IRulesetContentRegistration>(
            services => services.GetRequiredService<ContentPackInterpreter>());
        builder.Services.AddSingleton<RulesetContentRegistry>();
        builder.Services.AddSingleton<ContentPackReader>();
        builder.Services.AddSingleton<CharacterRulesets>();
        F05CharacterAdvancementContent.AddTo(builder.Services);
        if (includeCatalog)
        {
            builder.Services.AddSingleton<CharacterContentRegistration,
                CharacterContentRegistration<ContentPack>>();
            builder.Services.AddSingleton(services =>
            {
                var catalog = new CharacterContentCatalog(
                    services.GetRequiredService<ContentPackReader>(),
                    services.GetRequiredService<RulesetContentRegistry>(),
                    services.GetRequiredService<CharacterRulesets>(),
                    services.GetServices<CharacterContentRegistration>(),
                    services);
                catalog.AddEmbeddedPack(
                    typeof(Ruleset).Assembly, "Starlights.RuleSets.DND5E5.Content.srd-5.2.1.json");
                catalog.AddEmbeddedPack(
                    typeof(Ruleset).Assembly, "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json");
                catalog.AddEmbeddedPack(typeof(Ruleset).Assembly, F05CharacterAdvancementContent.ResourceName);
                catalog.AddEmbeddedPack(typeof(Ruleset).Assembly, F05CharacterAdvancementContent.SuccessorResourceName);
                catalog.AddEmbeddedPack(typeof(Ruleset).Assembly, F05CharacterAdvancementContent.WeaponResourceName);
                catalog.AddEmbeddedPack(typeof(Ruleset).Assembly, F05CharacterAdvancementContent.FighterSuccessorResourceName);
                return catalog;
            });
        }

        configure?.Invoke(builder.Services);
        return builder.Build();
    }

    private static async Task StartupFails(Action<IServiceCollection> configure, bool includeCatalog = false)
    {
        using var host = CreateHost(configure, includeCatalog);
        if (includeCatalog)
        {
            host.Services.GetRequiredService<CharacterContentCatalog>().AvailableOptions.Should()
                .Contain(option => option.Content.PackId == F05CharacterAdvancementContent.PackId);
        }

        var start = async () => await host.StartAsync();
        await start.Should().ThrowAsync<InvalidOperationException>();
    }

    private static FighterAdvancementProperty CreateAlteredAdvancement()
    {
        var parsed = ReadEmbeddedAdvancement();
        var levels = parsed.ClassLevels.ToArray();
        levels[0] = levels[0] with { WeaponMasteryChoices = levels[0].WeaponMasteryChoices + 1 };
        return new FighterAdvancementProperty(
            parsed.HitPointDie,
            parsed.AbilityScoreImprovement,
            levels,
            parsed.Subclasses);
    }

    private static FighterAdvancementProperty ReadEmbeddedAdvancement()
    {
        return ReadEmbeddedPack().Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!;
    }

    private static ContentPack ReadEmbeddedPack()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05.json")!;
        using var reader = new StreamReader(stream);
        var contentReader = new ContentPackReader(new RulesetContentRegistry([new ContentPackInterpreter()]));
        var document = contentReader.Read(reader.ReadToEnd());
        return new ContentPackInterpreter().Interpret(document);
    }

    private static void ReplaceAdvertisement(
        IServiceCollection services,
        Func<CapabilityAdvertisement, CapabilityAdvertisement> update)
    {
        var registration = services.Single(descriptor =>
            descriptor.ImplementationInstance is CapabilityAdvertisement advertisement
            && advertisement.Key == F05CharacterAdvancementContent.Key);
        var existing = registration.ImplementationInstance as CapabilityAdvertisement;
        existing.Should().NotBeNull();
        services.Remove(registration);
        services.AddSingleton(update(existing!));
    }

    private static void ReplaceDescriptor(
        IServiceCollection services,
        Func<RequiredCapabilityDescriptor, RequiredCapabilityDescriptor> update)
    {
        var registration = services.Single(descriptor =>
            descriptor.ImplementationInstance is RequiredCapabilityDescriptor binding
            && binding.Key == F05CharacterAdvancementContent.Key);
        var existing = registration.ImplementationInstance as RequiredCapabilityDescriptor;
        existing.Should().NotBeNull();
        services.Remove(registration);
        services.AddSingleton(update(existing!));
    }

    private sealed class RejectingPersistedCompositionContentValidatorResolver
        : IPersistedCompositionContentValidatorResolver
    {
        public IPersistedCompositionContentValidator ResolveRequired(
            CharacterCapabilityKey key,
            Type expectedCompositionType)
        {
            throw new CompositionContentValidatorConfigurationException(
                        "The injected test resolver does not serve the F05 capability.");
        }
    }

    private static ICharacterCapabilityProvider FakeProvider(CharacterCapabilityKey key)
    {
        return new FakeCapabilityProvider(key);
    }

    private sealed class FakeCapabilityProvider(CharacterCapabilityKey key) :
        ICharacterCapabilityProvider, ICharacterCompositionReconciler
    {
        public CharacterCapabilityKey Key { get; } = key;
        public string ExpectedRawPackSha256 => F05CharacterAdvancementContent.ExpectedRawPackSha256;
        public Type InterpreterType => typeof(ContentPackInterpreter);
        public Type CompositionType => typeof(CharacterComposition);
        public string AdapterId => F05CharacterAdvancementContent.AdapterId;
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
}

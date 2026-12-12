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

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class AuthoredHostDiscoveryTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ProductionCatalogDiscoversAuthoredContentWithoutLegacyF05Pins()
    {
        // arrange
        var builder = CreateBuilder();
        using var host = builder.Build();

        // act
        await host.StartAsync(TestContext.CancellationToken);
        var catalog = host.Services.GetRequiredService<CharacterContentCatalog>();
        var authored = catalog.Options.Single(option => option.Content.PackId == "srd-5.2.1-fighter-authored");
        var registry = host.Services.GetRequiredService<CharacterCapabilityRegistry>();

        // assert
        catalog.AvailableOptions.Should().NotContain(option => option.Content.PackId == "srd-5.2.1-f05");
        catalog.Options.Should().ContainSingle(option => option.Content.PackId == "srd521")
            .Which.Content.Should().Be(new CharacterContentBinding("srd521", "3.0.0", "srd521:character:adventurer"));
        authored.Content.PackVersion.Should().Be("1.9.0");
        var key = host.Services.GetRequiredService<AuthoredCapabilityManifest>().Keys.Keys
            .Single(candidate => candidate.Content == authored.Content);
        registry.ResolveRequired(key, typeof(CharacterComposition))
            .Should().BeOfType<AuthoredAdvancementCapabilityProvider>();
        var pack = host.Services.GetRequiredService<IRulesetContentInterpreter<ContentPack>>()
            .Interpret(catalog.GetContentPackDocument(authored.Content));
        var rules = new BuildRules(pack, authored.Content);
        var composition = rules.RecordChoice(rules.Initialize(authored.Content),
            $"{authored.Content.CharacterElementId}/class", ["srd521:class:fighter"]);
        var style = rules.View(composition).Selections.Single(selection => selection.Id.EndsWith("/fighting-style", StringComparison.Ordinal));
        style.CandidateResults.Should().ContainSingle(candidate => candidate.Element.Id == "srd521:fighting-style:defense"
            && candidate.Eligibility.State == EligibilityState.Eligible);
        catalog.AvailableOptions.Where(option => option.Content.PackId == authored.Content.PackId)
            .Select(option => option.Content.PackVersion).Should()
            .BeEquivalentTo(["1.9.0"]);
        await host.StopAsync(TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task ProductionHostRejectsAlteredAuthoredDigestAndMissingRegistryAlias()
    {
        // arrange
        var altered = CreateBuilder();
        var declarations = (AuthoredCapabilityDeclarations)altered.Services
            .Single(descriptor => descriptor.ServiceType == typeof(AuthoredCapabilityDeclarations)).ImplementationInstance!;
        altered.Services.RemoveAll<AuthoredCapabilityDeclarations>();
        altered.Services.AddSingleton(new AuthoredCapabilityDeclarations(declarations.Bindings.Select((binding, index) =>
            index == 0 ? binding with { ExpectedRawPackSha256 = new string('A', 64) } : binding)));
        using var alteredHost = altered.Build();
        var missingAlias = CreateBuilder();
        missingAlias.Services.RemoveAll<IPersistedCompositionContentValidatorResolver>();
        using var missingAliasHost = missingAlias.Build();

        // act
        var startAltered = async () => await alteredHost.StartAsync(TestContext.CancellationToken);
        var startMissingAlias = async () => await missingAliasHost.StartAsync(TestContext.CancellationToken);

        // assert
        await startAltered.Should().ThrowAsync<InvalidOperationException>();
        await startMissingAlias.Should().ThrowAsync<InvalidOperationException>();
    }

    [TestMethod]
    public async Task ProductionHostRejectsDuplicateOrMissingAuthoredDeclarationsAndAliases()
    {
        async Task AssertRejected(Action<IServiceCollection> change)
        {
            var builder = CreateBuilder();
            change(builder.Services);
            using var host = builder.Build();
            var start = async () => await host.StartAsync(TestContext.CancellationToken);
            await start.Should().ThrowAsync<InvalidOperationException>();
        }

        await AssertRejected(services =>
        {
            var original = (AuthoredCapabilityDeclarations)services
                .Single(descriptor => descriptor.ServiceType == typeof(AuthoredCapabilityDeclarations)).ImplementationInstance!;
            services.RemoveAll<AuthoredCapabilityDeclarations>();
            services.AddSingleton(new AuthoredCapabilityDeclarations(original.Bindings.Skip(1)));
        });
        await AssertRejected(services =>
        {
            var original = (AuthoredCapabilityDeclarations)services
                .Single(descriptor => descriptor.ServiceType == typeof(AuthoredCapabilityDeclarations)).ImplementationInstance!;
            services.RemoveAll<AuthoredCapabilityDeclarations>();
            services.AddSingleton(new AuthoredCapabilityDeclarations(original.Bindings.Concat([original.Bindings[0]])));
        });
        await AssertRejected(services =>
            services.AddSingleton<IPersistedCompositionContentValidatorResolver>(provider =>
                provider.GetRequiredService<CharacterCapabilityRegistry>()));
        await AssertRejected(services => services.RemoveAll<ICharacterCompositionReconcilerResolver>());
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
}

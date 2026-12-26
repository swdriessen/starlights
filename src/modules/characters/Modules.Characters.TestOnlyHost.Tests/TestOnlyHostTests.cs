using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.TEST;

namespace Starlights.Modules.Characters.TestOnlyHost.Tests;

[TestClass]
public sealed class TestOnlyHostTests(TestContext testContext)
{
    [TestMethod]
    public async Task Host_StartsAndInterpretsTestMarkerWithoutDndAssembly()
    {
        Directory.GetFiles(AppContext.BaseDirectory, "Starlights.RuleSets.DND5E5.dll").Should().BeEmpty();
        using var host = CreateHost();

        await host.StartAsync(testContext.CancellationToken);

        var catalog = host.Services.GetRequiredService<CharacterContentCatalog>();
        var option = catalog.Options.Should().ContainSingle().Which;
        option.RulesetId.Should().Be("TEST");
        var interpreter = host.Services.GetRequiredService<IRulesetContentInterpreter<TestContentPack>>();
        interpreter.Interpret(catalog.GetContentPackDocument(option.Content))
            .Markers["test:character:default"].Should().Be("registered");
        var rulesets = host.Services.GetRequiredService<CharacterRulesets>();
        rulesets.RulesetIds.Should().Equal("TEST");
        var ruleset = rulesets.GetRequired("TEST");
        ruleset.Should().NotBeAssignableTo<IRequiredCompositionContentValidation>();
        host.Services.GetRequiredService<IPersistedCompositionContentValidatorResolver>()
            .Should().BeOfType<RejectingPersistedCompositionContentValidatorResolver>();
        var character = Character.Create(Guid.NewGuid(), "Synthetic",
            new CharacterBuild(ruleset, option.Content, ruleset.Initialize(option.Content)));
        character.RulesetId.Should().Be("TEST");
        character.Build!.Composition.Should().BeOfType<TestCharacterComposition>();
        await host.StopAsync(testContext.CancellationToken);
    }

    [TestMethod]
    public async Task Host_RejectsMissingTypedInterpreterBeforeStartup()
    {
        using var host = CreateHost(missingTypedService: true);

        var start = async () => await host.StartAsync(testContext.CancellationToken);

        await start.Should().ThrowAsync<InvalidOperationException>();
    }

    private static IHost CreateHost(bool missingTypedService = false)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Services.AddSingleton<ICharacterRuleset, TestRuleset>();
        builder.Services.AddSingleton<IPersistedCompositionContentValidatorResolver,
            RejectingPersistedCompositionContentValidatorResolver>();
        builder.Services.AddSingleton<TestContentPackInterpreter>();
        if (!missingTypedService)
        {
            builder.Services.AddSingleton<IRulesetContentInterpreter<TestContentPack>>(
                services => services.GetRequiredService<TestContentPackInterpreter>());
        }
        builder.Services.AddSingleton<IRulesetContentRegistration>(
            services => services.GetRequiredService<TestContentPackInterpreter>());
        builder.Services.AddSingleton<CharacterContentRegistration, CharacterContentRegistration<TestContentPack>>();
        builder.Services.AddSingleton<RulesetContentRegistry>();
        builder.Services.AddSingleton<ContentPackReader>();
        builder.Services.AddSingleton<CharacterRulesets>();
        builder.Services.AddSingleton(services =>
        {
            var catalog = new CharacterContentCatalog(services.GetRequiredService<ContentPackReader>(),
                services.GetRequiredService<RulesetContentRegistry>(), services.GetRequiredService<CharacterRulesets>(),
                services.GetServices<CharacterContentRegistration>(), services);
            catalog.AddEmbeddedPack(typeof(TestRuleset).Assembly, "Starlights.RuleSets.TEST.Content.test.json");
            return catalog;
        });
        builder.Services.AddHostedService<StartupCatalog>();
        return builder.Build();
    }

    private sealed class RejectingPersistedCompositionContentValidatorResolver
        : IPersistedCompositionContentValidatorResolver
    {
        public IPersistedCompositionContentValidator ResolveRequired(
            CharacterCapabilityKey key,
            Type expectedCompositionType)
        {
            throw new CompositionContentValidatorConfigurationException(
                "The policy-free TestOnlyHost has no production persisted-content providers.");
        }
    }

    private sealed class StartupCatalog(CharacterContentCatalog catalog) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            _ = catalog.Options;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}

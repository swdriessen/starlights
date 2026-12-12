using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Application;
using Starlights.Application.Content;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Platform.Hosting;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Endpoints;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;
using Starlights.RuleSets.DND5E5.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class DndPlatformComponentTests
{
    [TestMethod]
    public void SelectedComponent_RequiresExplicitKeysAndPreservesInterpreterAlias()
    {
        // arrange
        var missing = WebApplication.CreateBuilder();
        SelectComponent(missing);
        using var missingProvider = missing.Services.BuildServiceProvider();
        var configured = WebApplication.CreateBuilder();
        configured.Services.AddSingleton(new AuthoredCapabilityKeys([]));
        configured.Services.AddSingleton<RulesetContentRegistry>();
        configured.Services.AddSingleton<CharacterRulesets>();
        SelectComponent(configured);
        using var provider = configured.Services.BuildServiceProvider();

        // act
        Action resolveMissing = () => missingProvider.GetRequiredService<ICharacterRuleset>();
        var ruleset = provider.GetRequiredService<ICharacterRuleset>();
        var interpreter = provider.GetRequiredService<IRulesetContentInterpreter<ContentPack>>();

        // assert
        resolveMissing.Should().Throw<InvalidOperationException>()
            .WithMessage("*AuthoredCapabilityKeys*");
        ruleset.Should().BeOfType<Ruleset>();
        provider.GetRequiredService<ICharacterRuleset>().Should().BeSameAs(ruleset);
        provider.GetRequiredService<IRulesetContentRegistration>().Should().BeSameAs(interpreter);
        provider.GetRequiredService<IRulesetContentInterpreter<ContentPack>>().Should().BeSameAs(interpreter);
        provider.GetServices<CharacterContentRegistration>().Should().ContainSingle();
    }

    [TestMethod]
    public void UnselectedComponent_IsNotDiscoveredFromItsAssembly()
    {
        // arrange
        var builder = WebApplication.CreateBuilder();

        // act
        builder.AddStarlightsPlatform(options =>
        {
            options.IsDiscoveryEnabled = false;
            options.AdditionalAssemblies.Add(typeof(DndPlatformComponent).Assembly);
        });

        // assert
        builder.Services.Should().NotContain(service => service.ServiceType == typeof(ICharacterRuleset));
        builder.Services.Should().NotContain(service =>
            service.ServiceType == typeof(IRulesetContentInterpreter<ContentPack>));
    }

    [TestMethod]
    public void ApplicationKeys_RejectMissingOrEmptyManifest()
    {
        // arrange
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var services = new ServiceCollection();
        using var missing = services.BuildServiceProvider();
        services.AddSingleton(new AuthoredCapabilityManifest([], [], reader, interpreter));
        using var empty = services.BuildServiceProvider();

        // act
        Action missingKeys = () => Program.CreateAuthoredCapabilityKeys(missing);
        Action emptyKeys = () => Program.CreateAuthoredCapabilityKeys(empty);

        // assert
        missingKeys.Should().Throw<InvalidOperationException>().WithMessage("*AuthoredCapabilityManifest*");
        emptyKeys.Should().Throw<InvalidOperationException>().WithMessage("*requires authored DND5E5*");
    }

    [TestMethod]
    public void Component_RejectsRepeatedServiceConfiguration()
    {
        // arrange
        var builder = WebApplication.CreateBuilder();
        var component = new DndPlatformComponent();
        component.ConfigureServices(builder);

        // act
        Action repeat = () => component.ConfigureServices(builder);

        // assert
        repeat.Should().Throw<InvalidOperationException>().WithMessage("*already registered*");
    }

    [TestMethod]
    [DataRow("projection", false)]
    [DataRow("projection", true)]
    [DataRow("options", false)]
    [DataRow("options", true)]
    public void DirectAndComponentRegistrations_RejectDuplicates(string registration, bool componentFirst)
    {
        // arrange
        var builder = WebApplication.CreateBuilder();
        Action component = () => SelectComponent(builder);
        Action direct = registration == "projection"
            ? () => builder.Services.AddDndBuildProjection()
            : () => builder.Services.AddAuthoredAdvancementOptions();
        (componentFirst ? component : direct)();

        // act
        var repeat = componentFirst ? direct : component;

        // assert
        repeat.Should().Throw<InvalidOperationException>().WithMessage("*already registered*");
    }

    [TestMethod]
    [DataRow("advancement", false)]
    [DataRow("advancement", true)]
    [DataRow("numeric", false)]
    [DataRow("numeric", true)]
    [DataRow("weapons", false)]
    [DataRow("weapons", true)]
    public async Task DirectAndComponentMappings_RejectDuplicates(string route, bool componentFirst)
    {
        // arrange
        var builder = WebApplication.CreateBuilder();
        await using var app = builder.Build();
        var component = new DndPlatformComponent();
        Action direct = route switch
        {
            "advancement" => app.MapAuthoredAdvancement,
            "numeric" => app.MapNumericFeatDecisions,
            "weapons" => app.MapAuthoredWeapons,
            _ => throw new ArgumentOutOfRangeException(nameof(route))
        };
        Action useComponent = () => component.UseComponent(app);
        (componentFirst ? useComponent : direct)();

        // act
        var repeat = componentFirst ? direct : useComponent;

        // assert
        repeat.Should().Throw<InvalidOperationException>().WithMessage("*already mapped*");
    }

    private static void SelectComponent(WebApplicationBuilder builder)
    {
        builder.AddStarlightsPlatform(options =>
        {
            options.IsDiscoveryEnabled = false;
            options.AddComponent<DndPlatformComponent>();
        });
    }
}

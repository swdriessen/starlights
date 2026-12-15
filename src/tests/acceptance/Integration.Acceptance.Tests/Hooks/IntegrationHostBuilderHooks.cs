using Microsoft.Extensions.DependencyInjection;
using Starlights.Integration.Drivers.Characters.Manage;
using Starlights.Integration.Drivers.Characters.Notifications;
using Starlights.Integration.Drivers.Identity;

namespace Starlights.Integration.Acceptance.Tests.Hooks;

[Binding]
public class IntegrationHostBuilderHooks
{
    public const string ScenarioContextKey = "ScenarioContext";

    private readonly ScenarioContext _scenarioContext;
    private readonly IntegrationHostBuilder _builder;
    private IntegrationHost? _host;

    public IntegrationHostBuilderHooks(TestContext testContext, ScenarioContext scenarioContext)
    {
        _scenarioContext = scenarioContext;

        _builder = IntegrationHost.CreateBuilder()
            .WithTestContext(testContext)
            .WithDriver<IdentityDriver>()
            .WithDriver<CharacterCreationDriver>()
            .WithDriver<CharacterNotificationsDriver>();
    }

    [BeforeScenario]
    public void BuildHost()
    {
        _host = _builder.Build();

        // inject the host and driver context into the scenario container to ease dependency resolution
        _scenarioContext.ScenarioContainer.RegisterInstanceAs<IIntegrationHost>(_host);
        _scenarioContext.ScenarioContainer.RegisterInstanceAs(_host.Services.GetRequiredService<IntegrationTestContext>());
    }

    [AfterScenario]
    public async Task DisposeHost()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }
}

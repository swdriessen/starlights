using Microsoft.Extensions.DependencyInjection;
using Starlights.Integration.Drivers.Characters;
using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.Drivers.Rulesets;

namespace Starlights.Integration.Acceptance.Tests.Hooks;

[Binding]
public class IntegrationHostBuilderHooks
{
    public const string ScenarioContextKey = "ScenarioContext";

    private readonly ScenarioContext _scenarioContext;
    private readonly TestContext _testContext;
    private readonly IntegrationTestEnvironment _environment;
    private readonly IntegrationHostBuilder _builder;
    private readonly ScenarioSessionContext _sessionContext = new();
    private IntegrationHost? _host;

    public IntegrationHostBuilderHooks(TestContext testContext, ScenarioContext scenarioContext)
    {
        _scenarioContext = scenarioContext;
        _testContext = testContext;

        _environment = new IntegrationTestEnvironment();

        _builder = IntegrationHost.CreateBuilder().WithStarlightsApplication()
            .WithTestContext(testContext)
            .WithTestEnvironment(_environment)
            .WithRealAuthentication()
            .WithIntegrationEmailInbox()
            .RegisterDriverContext<AccountDriverContext>()
            .WithDriver<IdentityDriver>()
            .WithDriver<AccountDriver>()
            .WithDriver<CharacterCreationDriver>()
            .WithDriver<CharacterBuildDriver>()
            .WithDriver<CharacterAbilityGenerationDriver>()
            .WithDriver<CharacterClassDriver>()
            .WithDriver<CharacterNotificationsDriver>()
            .WithDriver<RulesetDriver>();
    }

    [BeforeScenario]
    public async Task BuildHost()
    {
        await _builder.WithIsolatedApplicationStorageAsync(_environment.DataDirectory, _testContext.CancellationToken);

        _host = await _builder.BuildAsync(_testContext.CancellationToken);

        // inject the host and driver context into the scenario container to ease dependency resolution
        _scenarioContext.ScenarioContainer.RegisterInstanceAs<IIntegrationHost>(_host);
        _scenarioContext.ScenarioContainer.RegisterInstanceAs(_host.Services.GetRequiredService<IntegrationTestContext>());
        _scenarioContext.ScenarioContainer.RegisterInstanceAs(_host.Services.GetRequiredService<AccountDriverContext>());
        _scenarioContext.ScenarioContainer.RegisterInstanceAs(_sessionContext);
    }

    [AfterScenario]
    public async Task DisposeHost()
    {
        try
        {
            await _sessionContext.DisposeAsync();
        }
        finally
        {
            try
            {
                if (_host is not null)
                {
                    await _host.DisposeAsync();
                }
            }
            finally
            {
                await _environment.DisposeAsync();
            }
        }
    }
}

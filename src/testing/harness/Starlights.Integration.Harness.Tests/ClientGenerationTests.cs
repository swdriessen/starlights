using AwesomeAssertions;
using Starlights.Integration.Extensions;
using Starlights.Integration.Harness.Tests.Browser;

namespace Starlights.Integration.Harness.Tests;

/// <summary>Opt-in generation using the repository workflow and an isolated local OpenAPI host.</summary>
[TestClass]
public sealed class ClientGenerationTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory("ClientGeneration")]
    public async Task GenerateAgainstOwnedOpenApiHost()
    {
        if (Environment.GetEnvironmentVariable("STARLIGHTS_GENERATE_CLIENT") != "1")
        {
            Assert.Inconclusive("Client generation is explicitly opt-in because it updates generated files.");
        }
        var npm = Environment.GetEnvironmentVariable("STARLIGHTS_NPM_CLI")
            ?? throw new InvalidOperationException("Set STARLIGHTS_NPM_CLI to the installed npm-cli.js.");
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Starlights.slnx")))
        {
            root = root.Parent;
        }
        var frontend = Path.Combine(root!.FullName, "src", "frontend");
        await using var host = await new IntegrationHostBuilder().WithStarlightsApplication()
            .WithDriverAssemblies(typeof(ClientGenerationTests).Assembly)
            .WithTestContext(TestContext).WithBrowserEnvironment()
            .BuildAsync(TestContext.CancellationToken);
        var directory = host.BrowserEnvironment!.DataDirectory;
        var output = await OwnedNodeProcess.RunAsync(frontend,
            [npm, "run", "generate", "-w", "@starlights/api-client", "--",
                new Uri(host.BrowserEnvironment.BaseAddress, "/openapi/v1.json").AbsoluteUri],
            new Dictionary<string, string> { ["npm_config_offline"] = "true" },
            TestContext.CancellationToken, TimeSpan.FromMinutes(2));
        TestContext.WriteLine(output);
        output.Should().Contain("schema.d.ts");
        await host.DisposeAsync();
        Directory.Exists(directory).Should().BeFalse();
    }
}

using System.Security.Cryptography;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Integration.Extensions;
using Starlights.Integration.Harness.Tests.Browser;
using Starlights.Modules.Identity.Accounts;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class BrowserContractTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory("BrowserContracts")]
    [DataRow("packages/api-client/tests/dnd-openapi-http.test.mjs")]
    [DataRow("apps/builder-app/dnd-envelope-http.test.mjs")]
    public async Task ExistingLiveContract_RunsAgainstOwnedLoopbackEnvironment(string script)
    {
        // arrange
        if (Environment.GetEnvironmentVariable("STARLIGHTS_RUN_BROWSER_CONTRACTS") != "1")
        {
            Assert.Inconclusive("Opt in with STARLIGHTS_RUN_BROWSER_CONTRACTS=1; requires installed Node >=22.18 and frontend dependencies.");
        }

        var frontend = FindFrontendDirectory();
        var versionText = await OwnedNodeProcess.RunAsync(frontend, ["--version"],
            new Dictionary<string, string>(), TestContext.CancellationToken, TimeSpan.FromSeconds(10));
        var version = Version.Parse(versionText.Trim().TrimStart('v'));
        (version.Major == 22 && version.Minor >= 18 || version.Major >= 24).Should()
            .BeTrue("live checks require Node 22.18+ on 22.x or 24+ for native TypeScript stripping");
        var builder = new IntegrationHostBuilder().WithStarlightsApplication()
            .WithDriverAssemblies(typeof(BrowserContractTests).Assembly)
            .WithBrowserEnvironment();
        await using var host = await builder.BuildAsync(TestContext.CancellationToken);
        var username = "contract-" + Guid.NewGuid().ToString("N");
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) + "-aA1!";
        using (var scope = host.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAccountAdministration>()
                .CreateAsync(username, password, TestContext.CancellationToken);
        }

        var environment = new Dictionary<string, string>
        {
            ["STARLIGHTS_SCHEMA_TEST_URL"] = host.BrowserEnvironment!.BaseAddress.AbsoluteUri,
            ["STARLIGHTS_SCHEMA_TEST_USERNAME"] = username,
            ["STARLIGHTS_SCHEMA_TEST_PASSWORD"] = password
        };
        var directory = host.BrowserEnvironment.DataDirectory;

        // act
        var output = await OwnedNodeProcess.RunAsync(frontend, ["--test", script], environment,
            TestContext.CancellationToken, TimeSpan.FromMinutes(2));
        await host.DisposeAsync();

        // assert
        TestContext.WriteLine(output);
        output.Should().Contain("pass 1");
        output.Should().Contain("fail 0");
        Directory.Exists(directory).Should().BeFalse();
    }

    private static string FindFrontendDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var frontend = Path.Combine(directory.FullName, "src", "frontend");
            if (File.Exists(Path.Combine(frontend, "package.json")) && File.Exists(Path.Combine(directory.FullName, "Starlights.slnx")))
            {
                return frontend;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Run the live contract tests from their repository checkout.");
    }
}

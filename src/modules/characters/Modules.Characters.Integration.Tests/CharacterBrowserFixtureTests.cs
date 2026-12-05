using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Starlights.Integration;
using Starlights.Integration.Extensions;
using Starlights.Modules.Characters.Integration.Tests;
using Starlights.Modules.Identity.Accounts;

namespace Modules.Characters.Integration.Tests;

/// <summary>
/// Opt-in, bounded live host for independent browser exploration.
/// </summary>
[TestClass]
public sealed class CharacterBrowserFixtureTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory("BrowserFixture")]
    public async Task RunIsolatedBrowserFixture()
    {
        // arrange
        if (Environment.GetEnvironmentVariable("STARLIGHTS_BROWSER_FIXTURE") != "1")
        {
            Assert.Inconclusive("Opt in explicitly to run the interactive browser fixture.");
        }

        var readyPath = Required("STARLIGHTS_FIXTURE_READY");
        var stopPath = Required("STARLIGHTS_FIXTURE_STOP");
        var username = Required("STARLIGHTS_FIXTURE_USERNAME");
        var password = Required("STARLIGHTS_FIXTURE_PASSWORD");
        var pin = Required("STARLIGHTS_FIXTURE_PIN");
        if (!Path.IsPathFullyQualified(readyPath) || !Path.IsPathFullyQualified(stopPath)
            || string.Equals(readyPath, stopPath, StringComparison.OrdinalIgnoreCase)
            || File.Exists(stopPath))
        {
            throw new InvalidOperationException("Use distinct absolute readiness and absent stop-file paths.");
        }

        if (pin is not ("1.2.0" or "1.3.0"))
        {
            throw new InvalidOperationException("Fixture pin must be 1.2.0 or 1.3.0.");
        }

        var duration = Environment.GetEnvironmentVariable("STARLIGHTS_FIXTURE_SECONDS") ?? "1800";
        if (!int.TryParse(duration, out var seconds) || seconds is < 1 or > 1800)
        {
            throw new InvalidOperationException("Fixture duration must be between 1 and 1800 seconds.");
        }

        // Reserve the caller-owned rendezvous file without overwriting existing data.
        await using var ready = new FileStream(readyPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        var builder = new IntegrationHostBuilder()
            .WithDriverAssemblies(typeof(CharacterBrowserFixtureTests).Assembly)
            .WithBrowserEnvironment();
        if (pin == "1.2.0")
        {
            // Same production pack and catalog seam used by the existing 1.2 mastery tests.
            builder.ConfigureServices(services =>
                CharacterTestContent.ConfigureServices(services, configure: FighterChoiceIntegrationTests.AddWeaponFixture));
        }

        // act
        await using var host = await builder.BuildAsync(TestContext.CancellationToken);
        using (var scope = host.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAccountAdministration>()
                .CreateAsync(username, password, TestContext.CancellationToken);
        }

        var environment = host.BrowserEnvironment!;
        await JsonSerializer.SerializeAsync(ready, new
        {
            origin = environment.BaseAddress.AbsoluteUri,
            dataDirectory = environment.DataDirectory,
            pin
        }, cancellationToken: TestContext.CancellationToken);
        await ready.FlushAsync(TestContext.CancellationToken);
        await ready.DisposeAsync();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(seconds));
        try
        {
            while (!File.Exists(stopPath))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250), deadline.Token);
            }
        }
        catch (OperationCanceledException) when (!TestContext.CancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("Browser fixture deadline expired before the stop file was created.");
        }

        // assert - disposal occurs on leaving this scope, even on cancellation or failure.
        Assert.IsTrue(File.Exists(stopPath));
    }

    private static string Required(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new InvalidOperationException($"Set {name} for the browser fixture.");
    }
}

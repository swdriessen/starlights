using Microsoft.Extensions.DependencyInjection;
using Starlights.Integration.Extensions;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
[Ignore("Only E2E tests use Aspire for now.")]
public sealed class AspireHarnessTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    // Cold isolated Aspire startup and migrations require a longer budget.
    [Timeout(300_000, CooperativeCancellation = true)]
    // Keep resource-intensive isolated Aspire startups serial within this module.
    [DoNotParallelize]
    public async Task DynamicEndpointsAndDriver_AreOwnedByHost()
    {
        // arrange
        var host = await IntegrationHost.CreateBuilder().WithStarlightsApplication()
            .WithStarlightsAspireAppHost()
            .WithAspireBuilderStopped()
            .WithDriver<DisposalProbe>()
            .ConfigureOptions(options => options.TestTimeout = TimeSpan.FromSeconds(300))
            .BuildAspireAsync(TestContext.CancellationToken);
        DisposalProbe? probe = null;
        try
        {
            probe = host.GetDriver<DisposalProbe>();
            var endpoints = host.Services.GetRequiredService<AspireBrowserEndpoints>();
            using var gateway = host.CreateClient();
            using var inbox = new HttpClient { BaseAddress = endpoints.Mailpit };
            // act
            using var api = await gateway.GetAsync("/api/identity/antiforgery", TestContext.CancellationToken);
            using var mail = await inbox.GetAsync("/api/v1/info", TestContext.CancellationToken);
            using var unavailable = new HttpClient { BaseAddress = endpoints.Gateway, Timeout = TimeSpan.FromSeconds(5) };
            bool builderRespondedSuccessfully;
            try
            {
                using var response = await unavailable.GetAsync("/builder/", TestContext.CancellationToken);
                builderRespondedSuccessfully = response.IsSuccessStatusCode;
            }
            catch (OperationCanceledException) when (!TestContext.CancellationToken.IsCancellationRequested)
            {
                builderRespondedSuccessfully = false;
            }

            // assert
            Assert.AreEqual(endpoints.Gateway, gateway.BaseAddress);
            Assert.IsTrue(api.IsSuccessStatusCode);
            Assert.IsTrue(mail.IsSuccessStatusCode);
            Assert.IsFalse(builderRespondedSuccessfully);
            Assert.IsFalse(probe.Disposed);
        }
        finally
        {
            await host.DisposeAsync();
        }
        Assert.IsTrue(probe!.Disposed);
    }

    [TestMethod]
    // Cold isolated Aspire startup and migrations require a longer budget.
    [Timeout(300_000, CooperativeCancellation = true)]
    // Keep resource-intensive isolated Aspire startups serial within this module.
    [DoNotParallelize]
    public async Task FailedSetup_StopsOwnedGateway()
    {
        // arrange
        Uri? gateway = null;
        var builder = IntegrationHost.CreateBuilder().WithStarlightsApplication()
            .WithStarlightsAspireAppHost()
            .WithAspireBuilderStopped()
            .WithDriver<DisposalProbe>()
            .ConfigureOptions(options => options.TestTimeout = TimeSpan.FromSeconds(300))
            .ConfigureServices(services =>
            {
                gateway = ((AspireBrowserEndpoints)services.Single(item =>
                    item.ServiceType == typeof(AspireBrowserEndpoints)).ImplementationInstance!).Gateway;
                throw new InvalidOperationException("Intentional setup failure.");
            });

        // act
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => builder.BuildAspireAsync(TestContext.CancellationToken));

        // assert
        Assert.AreEqual("Intentional setup failure.", error.Message);
        Assert.IsNotNull(gateway);
        using var client = new HttpClient { BaseAddress = gateway, Timeout = TimeSpan.FromSeconds(5) };
        await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetAsync("/api/identity/antiforgery", TestContext.CancellationToken));
    }

    public sealed class DisposalProbe : IDriver, IAsyncDisposable
    {
        public bool Disposed { get; private set; }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}

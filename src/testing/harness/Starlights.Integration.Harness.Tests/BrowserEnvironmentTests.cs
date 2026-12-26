using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Antiforgery;
using AwesomeAssertions;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Starlights.Integration.Extensions;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Identity.Features.Antiforgery;
using Starlights.Modules.Identity.Features.Session;
using Starlights.Modules.Identity.Features.SignIn;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class BrowserEnvironmentTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Default_RemainsInMemory_AndOptInRequiresAsyncBuild()
    {
        // arrange
        await using var host = CreateBuilder().Build();

        // assert
        host.BrowserEnvironment.Should().BeNull();
        host.Services.GetRequiredService<IServer>().Should().BeOfType<TestServer>();
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            new IntegrationHostBuilder().WithStarlightsApplication().WithBrowserEnvironment().Build());
    }

    [TestMethod]
    public async Task Loopback_RealCookiesAndAntiforgery_IndependentHostsAndCleanup()
    {
        // arrange
        var builder = CreateBuilder().WithBrowserEnvironment();
        await using var first = await builder.BuildAsync(TestContext.CancellationToken);
        await using var second = await builder.BuildAsync(TestContext.CancellationToken);
        var firstEnvironment = first.BrowserEnvironment!;
        var secondEnvironment = second.BrowserEnvironment!;
        firstEnvironment.BaseAddress.Host.Should().Be("127.0.0.1");
        firstEnvironment.BaseAddress.Port.Should().BeGreaterThan(0);
        firstEnvironment.BaseAddress.Should().NotBe(secondEnvironment.BaseAddress);
        firstEnvironment.DataDirectory.Should().NotBe(secondEnvironment.DataDirectory);
        var username = Guid.NewGuid().ToString("N");
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) + "-aA1!";
        Guid owner;
        using (var scope = first.Services.CreateScope())
        {
            owner = await scope.ServiceProvider.GetRequiredService<IAccountAdministration>()
                .CreateAsync(username, password, TestContext.CancellationToken);
        }

        // act - real socket, no factory handler
        using var socket = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = firstEnvironment.BaseAddress
        };
        using var anonymous = await socket.GetAsync("/api/identity/session", TestContext.CancellationToken);
        using var noToken = await socket.PostAsJsonAsync("/api/identity/sign-in",
            new SignInRequest { Username = username, Password = password }, TestContext.CancellationToken);

        // assert
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        noToken.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // act - sign in on the owning host
        using var browser = first.CreateBrowserClient();
        using var login = await SignIn(browser, username, password, TestContext.CancellationToken);
        var session = await browser.GetFromJsonAsync<SessionResponse>(
            "/api/identity/session", TestContext.CancellationToken);
        using var otherBrowser = second.CreateBrowserClient();
        using var otherLogin = await SignIn(otherBrowser, username, password, TestContext.CancellationToken);
        await first.DisposeAsync();
        await first.DisposeAsync();

        // assert
        login.StatusCode.Should().Be(HttpStatusCode.NoContent);
        session!.UserId.Should().Be(owner);
        otherLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        Directory.Exists(firstEnvironment.DataDirectory).Should().BeFalse();
        Directory.Exists(secondEnvironment.DataDirectory).Should().BeTrue();
        using var secondReady = await otherBrowser.GetAsync("/api/identity/antiforgery", TestContext.CancellationToken);
        secondReady.StatusCode.Should().Be(HttpStatusCode.OK);
        await Assert.ThrowsAsync<HttpRequestException>(() => socket.GetAsync(
            "/api/identity/antiforgery", TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task SetupFailure_DeletesOwnedDirectory_AndCancellationDoesNotAllocate()
    {
        // arrange
        string? directory = null;
        var builder = CreateBuilder().WithBrowserEnvironment().ConfigureServices(services =>
        {
            directory = ((IntegrationHostOptions)services.Single(item =>
                item.ServiceType == typeof(IntegrationHostOptions)).ImplementationInstance!).DataDirectory;
            throw new InvalidOperationException("Intentional setup failure.");
        });

        // act
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => builder.BuildAsync(TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
            new IntegrationHostBuilder().WithStarlightsApplication().WithBrowserEnvironment().BuildAsync(new CancellationToken(true)));

        // assert
        directory.Should().NotBeNull();
        Directory.Exists(directory).Should().BeFalse();
    }

    [TestMethod]
    public async Task StartupCancellation_IsObservedAndCleansOwnedStorage()
    {
        // arrange
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        string? directory = null;
        var builder = CreateBuilder().WithBrowserEnvironment().ConfigureServices(services =>
        {
            directory = ((IntegrationHostOptions)services.Single(item =>
                item.ServiceType == typeof(IntegrationHostOptions)).ImplementationInstance!).DataDirectory;
            services.AddSingleton<IHostedService>(new CancelStartupService(cancellation));
        });

        // act
        await Assert.ThrowsAsync<OperationCanceledException>(() => builder.BuildAsync(cancellation.Token));

        // assert
        directory.Should().NotBeNull();
        Directory.Exists(directory).Should().BeFalse();
    }

    [TestMethod]
    public async Task CallerCannotAddListener_OrReuseExternalStorage()
    {
        // arrange
        await using var storage = new IntegrationTestEnvironment();
        var listeners = CreateBuilder().WithBrowserEnvironment().ConfigureServices(services =>
            services.Configure<KestrelServerOptions>(options => options.ListenAnyIP(0)));
        var externalStorage = CreateBuilder().WithBrowserEnvironment().WithTestEnvironment(storage);
        var fakeAuthentication = CreateBuilder().WithBrowserEnvironment()
            .ConfigureOptions(options => options.UseTestAuthentication = true);
        var changedAntiforgery = CreateBuilder().WithBrowserEnvironment().ConfigureServices(services =>
            services.Configure<AntiforgeryOptions>(options => options.HeaderName = "BYPASS"));

        // act
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => listeners.BuildAsync(TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => externalStorage.BuildAsync(TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => fakeAuthentication.BuildAsync(TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => changedAntiforgery.BuildAsync(TestContext.CancellationToken));

        // assert
        Directory.Exists(storage.DataDirectory).Should().BeTrue();
    }

    [TestMethod]
    public async Task SynchronousDisposal_StopsListenerAndDeletesOnlyOwnedDirectory()
    {
        // arrange
        await using var other = new IntegrationTestEnvironment();
        var host = await CreateBuilder().WithBrowserEnvironment().BuildAsync(TestContext.CancellationToken);
        var environment = host.BrowserEnvironment!;
        using var socket = new HttpClient { BaseAddress = environment.BaseAddress };

        // act
        host.Dispose();
        host.Dispose();
        await host.DisposeAsync();

        // assert
        Directory.Exists(environment.DataDirectory).Should().BeFalse();
        Directory.Exists(other.DataDirectory).Should().BeTrue();
        await Assert.ThrowsAsync<HttpRequestException>(() => socket.GetAsync(
            "/api/identity/antiforgery", TestContext.CancellationToken));
    }

    private static IntegrationHostBuilder CreateBuilder()
    {
        return new IntegrationHostBuilder().WithStarlightsApplication().WithDriverAssemblies(typeof(BrowserEnvironmentTests).Assembly);
    }

    private static async Task<HttpResponseMessage> SignIn(
        HttpClient browser, string username, string password, CancellationToken cancellationToken)
    {
        var token = await browser.GetFromJsonAsync<AntiforgeryResponse>(
            "/api/identity/antiforgery", cancellationToken) ?? throw new InvalidOperationException("Missing token.");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/identity/sign-in")
        {
            Content = JsonContent.Create(new SignInRequest { Username = username, Password = password })
        };
        request.Headers.Add(token.HeaderName, token.RequestToken);
        return await browser.SendAsync(request, cancellationToken);
    }

    private sealed class CancelStartupService(CancellationTokenSource cancellation) : IHostedService
    {
        public async Task StartAsync(CancellationToken cancellationToken)
        {
            cancellation.Cancel();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}

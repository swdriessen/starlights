using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Integration;
using Starlights.Integration.Authentication;
using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.Extensions;
using Starlights.Modules.Identity.Data;
using Starlights.Modules.Identity.Features.Antiforgery;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class IdentityDriverTests
{
    private IntegrationTestEnvironment _environment = null!;
    private IntegrationHostBuilder _builder = null!;
    private IntegrationHost _host = null!;
    private HttpClient _owner = null!;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public async Task Initialize()
    {
        _environment = new IntegrationTestEnvironment();
        await using var db = new IdentityContext(new DbContextOptionsBuilder<IdentityContext>()
            .UseSqlite($"Data Source={Path.Combine(_environment.DataDirectory, "identity.db")};Pooling=False").Options);
        await db.Database.EnsureCreatedAsync(TestContext.CancellationToken);

        var identityContext = new IdentityDriverContext();
        _builder = new IntegrationHostBuilder().WithStarlightsApplication()
            .WithTestEnvironment(_environment)
            .WithRealAuthentication()
            .WithTestContext(TestContext, TimeSpan.FromMinutes(10))
            .WithDriverAssemblies(typeof(IdentityDriver).Assembly)
            .ConfigureServices(services =>
            {
                services.AddSingleton(identityContext);
                services.RemoveAll<DbContextOptions<IdentityContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<IdentityContext>>();
                services.AddDbContext<IdentityContext>(options =>
                    options.UseSqlite($"Data Source={Path.Combine(_environment.DataDirectory, "identity.db")};Pooling=False"));
            });

        _host = _builder.Build();
        var identity = _host.GetDriver<IdentityDriver>();
        await identity.CreateAccount();
        await identity.CreateAccount("other");
        _owner = await identity.SignIn();
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        _owner?.Dispose();
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }

        if (_environment is not null)
        {
            await _environment.DisposeAsync();
        }
    }

    [TestMethod]
    public async Task IdentityDriverCreatesAccountsAndRetainsCredentialsAcrossHostRestart()
    {
        var identity = _host.GetDriver<IdentityDriver>();
        var defaultSession = await identity.GetSession(_owner);
        defaultSession.Username.Should().Be("owner");

        var customId = await identity.CreateAccount("custom", "Custom-fixture-43!");
        var anotherId = await identity.CreateAccount("another");
        using (var custom = await identity.SignIn("custom"))
        using (var another = await identity.SignIn("another"))
        {
            var customSession = await identity.GetSession(custom);
            var anotherSession = await identity.GetSession(another);
            customSession.UserId.Should().Be(customId);
            anotherSession.UserId.Should().Be(anotherId);
            customId.Should().NotBe(anotherId);
        }

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => identity.CreateAccount("custom", "Different-fixture-44!"));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => identity.CreateAccount("invalid", "weak"));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => identity.SignIn("invalid"));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => identity.SignIn("missing"));

        _owner.Dispose();
        await _host.DisposeAsync();
        _host = _builder.Build();
        var reopenedIdentity = _host.GetDriver<IdentityDriver>();
        using var reopened = await reopenedIdentity.SignIn("custom");
        var reopenedSession = await reopenedIdentity.GetSession(reopened);
        reopenedSession.UserId.Should().Be(customId);
    }

    [TestMethod]
    public async Task IdentityDriverOpensSessionAndReusesItsAccount()
    {
        var identity = _host.GetDriver<IdentityDriver>();

        await using var first = await identity.OpenSessionAsync("session-owner");
        var firstSession = await identity.GetSession(first.Client);
        await using var reopened = await identity.OpenSessionAsync("session-owner");
        var reopenedSession = await identity.GetSession(reopened.Client);

        first.Username.Should().Be("session-owner");
        first.AccountId.Should().NotBeEmpty();
        firstSession.UserId.Should().Be(first.AccountId);
        reopened.AccountId.Should().Be(first.AccountId);
        reopenedSession.UserId.Should().Be(first.AccountId);
    }

    [TestMethod]
    public async Task BrowserRequestHandlerCachesAntiforgeryTokensPerBrowserUntilCleared()
    {
        var writes = _host.Services.GetRequiredService<BrowserRequestHandler>();
        var firstHandler = new AntiforgeryProbeHandler("first");
        var secondHandler = new AntiforgeryProbeHandler("second");
        using var first = new HttpClient(firstHandler) { BaseAddress = new Uri("https://localhost") };
        using var second = new HttpClient(secondHandler) { BaseAddress = new Uri("https://localhost") };

        var firstWrites = await Task.WhenAll(
            writes.PostJson(first, "/write", new { }),
            writes.PostJson(first, "/write", new { }));
        foreach (var response in firstWrites)
        {
            using (response)
            {
                response.StatusCode.Should().Be(HttpStatusCode.NoContent);
            }
        }

        using (var response = await writes.PostJson(second, "/write", new { }))
        {
            response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        firstHandler.TokenRequests.Should().Be(1);
        secondHandler.TokenRequests.Should().Be(1);
        await writes.ClearAntiforgeryToken(first);
        firstHandler.FailNextTokenRequest = true;
        await Assert.ThrowsExactlyAsync<HttpRequestException>(() => writes.PostJson(first, "/write", new { }));
        using (var response = await writes.PostJson(first, "/write", new { }))
        {
            response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        using (var response = await writes.PostJson(second, "/write", new { }))
        {
            response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        firstHandler.TokenRequests.Should().Be(3);
        secondHandler.TokenRequests.Should().Be(1);
    }

    [TestMethod]
    public async Task IdentityDriverUsesAntiforgeryForIndependentSignedInBrowsers()
    {
        var identity = _host.GetDriver<IdentityDriver>();
        var writes = _host.Services.GetRequiredService<BrowserRequestHandler>();
        using var other = await identity.SignIn("other");
        using var ownerSignOut = await writes.PostJson(_owner, "/api/identity/sign-out", new { });
        using var otherSignOut = await writes.PostJson(other, "/api/identity/sign-out", new { });
        ownerSignOut.StatusCode.Should().Be(HttpStatusCode.NoContent);
        otherSignOut.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [TestMethod]
    public async Task BrowserRequestHandler_UsesIntegrationTimeoutForTokenRequests()
    {
        // arrange
        using var context = new IntegrationTestContext(TestContext, TimeSpan.FromSeconds(2));
        var writes = new BrowserRequestHandler(context);
        var handler = new BlockingTokenHandler();
        using var browser = new HttpClient(handler) { BaseAddress = new Uri("https://localhost") };

        // act
        var write = writes.PostJson(browser, "/write", new { });
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken);

        // assert
        await Assert.ThrowsAsync<OperationCanceledException>(() => write);
    }

    private sealed class BlockingTokenHandler : HttpMessageHandler
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Started.SetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed class AntiforgeryProbeHandler(string name) : HttpMessageHandler
    {
        private int _tokenRequests;

        public int TokenRequests => _tokenRequests;
        public bool FailNextTokenRequest { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Get && request.RequestUri?.AbsolutePath == "/api/identity/antiforgery")
            {
                await Task.Yield();
                var sequence = Interlocked.Increment(ref _tokenRequests);
                if (FailNextTokenRequest)
                {
                    FailNextTokenRequest = false;
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new AntiforgeryResponse($"{name}-{sequence}", "X-CSRF-TOKEN"))
                };
            }

            var validToken = request.Headers.TryGetValues("X-CSRF-TOKEN", out var values)
                && values.Single() == $"{name}-{_tokenRequests}";
            return new HttpResponseMessage(validToken ? HttpStatusCode.NoContent : HttpStatusCode.BadRequest);
        }
    }
}

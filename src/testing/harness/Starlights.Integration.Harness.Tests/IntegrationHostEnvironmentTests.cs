using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Starlights.Integration;
using Starlights.Integration.Extensions;
using Starlights.Modules.Identity.Accounts;
using Starlights.Modules.Identity.Data;
using Starlights.Modules.Identity.Features.Antiforgery;
using Starlights.Modules.Identity.Features.Session;
using Starlights.Modules.Identity.Features.SignIn;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class IntegrationHostEnvironmentTests : IntegrationTestBase
{
    private const string _password = "Character-fixture-only-42!";

    [TestMethod]
    public async Task HostLogging_PreservesLocalDiagnosticsWithoutProductionExporter()
    {
        // arrange
        using var diagnostics = new RecordingLoggerProvider();
        await using var environment = new IntegrationTestEnvironment();
        var builder = new IntegrationHostBuilder().WithStarlightsApplication()
            .WithDriverAssemblies(typeof(IntegrationHostEnvironmentTests).Assembly)
            .WithTestEnvironment(environment)
            .WithTestContext(TestContext)
            .ConfigureServices(services => services.AddLogging(logging => logging.AddProvider(diagnostics)));
        await builder.WithIsolatedApplicationStorageAsync(environment.DataDirectory, TestContext.CancellationToken);
        await using var host = builder.Build();

        // act
        host.Services.GetRequiredService<ILogger<IntegrationHostEnvironmentTests>>()
            .LogWarning("Integration diagnostic probe");

        // assert
        diagnostics.Messages.Should().Contain("Integration diagnostic probe");
    }

    [TestMethod]
    public async Task RealAuthentication_ReusesIdentityAcrossHostRebuildAndCleansEnvironment()
    {
        await using var environment = new IntegrationTestEnvironment();
        await using var otherEnvironment = new IntegrationTestEnvironment();
        var dataDirectory = environment.DataDirectory;
        otherEnvironment.DataDirectory.Should().NotBe(dataDirectory);
        var builder = CreateHostBuilder(environment);
        Guid ownerId;

        await using (var firstHost = builder.Build())
        {
            AssertEnvironment(firstHost, environment);
            await InitializeIdentityDatabase(firstHost);
            using (var scope = firstHost.Services.CreateScope())
            {
                ownerId = await scope.ServiceProvider.GetRequiredService<IAccountAdministration>()
                    .CreateAsync("owner", _password, firstHost.CancellationToken);
            }

            using var anonymous = firstHost.CreateBrowserClient();
            using var anonymousSession = await anonymous.GetAsync(
                "/api/identity/session", firstHost.CancellationToken);
            anonymousSession.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            using var owner = firstHost.CreateBrowserClient();
            using var login = await SignIn(owner, firstHost.CancellationToken);
            login.StatusCode.Should().Be(HttpStatusCode.NoContent,
                await login.Content.ReadAsStringAsync(firstHost.CancellationToken));
            var session = await owner.GetFromJsonAsync<SessionResponse>(
                "/api/identity/session", firstHost.CancellationToken);
            session.Should().NotBeNull();
            session!.UserId.Should().Be(ownerId);
        }

        Directory.Exists(dataDirectory).Should().BeTrue();

        await using (var secondHost = builder.Build())
        {
            AssertEnvironment(secondHost, environment);
            await InitializeIdentityDatabase(secondHost);
            using var owner = secondHost.CreateBrowserClient();
            using var login = await SignIn(owner, secondHost.CancellationToken);
            login.StatusCode.Should().Be(HttpStatusCode.NoContent,
                await login.Content.ReadAsStringAsync(secondHost.CancellationToken));
            var session = await owner.GetFromJsonAsync<SessionResponse>(
                "/api/identity/session", secondHost.CancellationToken);
            session.Should().NotBeNull();
            session!.UserId.Should().Be(ownerId);
        }

        await environment.DisposeAsync();
        Directory.Exists(dataDirectory).Should().BeFalse();
        Directory.Exists(otherEnvironment.DataDirectory).Should().BeTrue();
    }

    [TestMethod]
    public async Task HostDisposal_WaitsForHostedServiceToReleaseStorageBeforeEnvironmentCleanup()
    {
        // arrange: a hosted service that, like a loaded domain-event poller, needs longer than a moment to stop
        await using var environment = new IntegrationTestEnvironment();
        var storage = new SlowStoppingStorageService(
            Path.Combine(environment.DataDirectory, "service.db"), TimeSpan.FromSeconds(5));
        await using var host = new IntegrationHostBuilder().WithStarlightsApplication()
            .WithDriverAssemblies(typeof(IntegrationHostEnvironmentTests).Assembly)
            .WithTestContext(TestContext)
            .WithTestEnvironment(environment)
            .ConfigureServices(services => services.AddSingleton<IHostedService>(storage))
            .Build();
        await storage.Opened.WaitAsync(TestContext.CancellationToken);

        // act
        await host.DisposeAsync();
        IOException? cleanup = null;
        try
        {
            await environment.DisposeAsync();
        }
        catch (IOException exception)
        {
            cleanup = exception;
        }

        // assert
        storage.Released.Should().BeTrue();
        cleanup.Should().BeNull();
        Directory.Exists(environment.DataDirectory).Should().BeFalse();
    }

    [TestMethod]
    public async Task DefaultHostClient_RetainsTestAuthentication()
    {
        var builder = new IntegrationHostBuilder().WithStarlightsApplication()
            .WithDriverAssemblies(typeof(IntegrationHostEnvironmentTests).Assembly)
            .WithTestContext(TestContext);
        await using var host = builder.Build();
        using var client = host.CreateClient();

        using var response = await client.GetAsync("/api/identity/session", host.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK,
            await response.Content.ReadAsStringAsync(host.CancellationToken));
    }

    [TestMethod]
    public async Task IsolatedStorage_OverlappingHostsRemainUsableAndPreserveIdentityAfterRestart()
    {
        // arrange
        await using var environment = new IntegrationTestEnvironment();
        var directory = Directory.CreateDirectory(Path.Combine(environment.DataDirectory, "storage;isolated")).FullName;
        var builder = new IntegrationHostBuilder().WithStarlightsApplication()
            .WithDriverAssemblies(typeof(IntegrationHostEnvironmentTests).Assembly)
            .WithTestContext(TestContext)
            .WithTestEnvironment(environment)
            .WithRealAuthentication();
        await builder.WithIsolatedApplicationStorageAsync(directory, TestContext.CancellationToken);
        Guid ownerId;
        await using (var first = builder.Build())
        {
            using (var scope = first.Services.CreateScope())
            {
                ownerId = await scope.ServiceProvider.GetRequiredService<IAccountAdministration>()
                    .CreateAsync("owner", _password, first.CancellationToken);
            }

            await using var second = builder.Build();
            using var firstBrowser = first.CreateBrowserClient();
            using var secondBrowser = second.CreateBrowserClient();
            using var firstLogin = await SignIn(firstBrowser, first.CancellationToken);
            firstLogin.StatusCode.Should().Be(HttpStatusCode.NoContent);

            // act
            await first.DisposeAsync();
            using var login = await SignIn(secondBrowser, second.CancellationToken);
            var session = await secondBrowser.GetFromJsonAsync<SessionResponse>(
                "/api/identity/session", second.CancellationToken);

            // assert
            login.StatusCode.Should().Be(HttpStatusCode.NoContent);
            session.Should().NotBeNull();
            session!.UserId.Should().Be(ownerId);
        }

        await builder.WithIsolatedApplicationStorageAsync(directory, TestContext.CancellationToken);
        await using var reopened = builder.Build();
        using var browser = reopened.CreateBrowserClient();
        using var reopenedLogin = await SignIn(browser, reopened.CancellationToken);
        reopenedLogin.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var reopenedSession = await browser.GetFromJsonAsync<SessionResponse>(
            "/api/identity/session", reopened.CancellationToken);
        reopenedSession.Should().NotBeNull();
        reopenedSession!.UserId.Should().Be(ownerId);
    }

    [TestMethod]
    public async Task IsolatedStorage_RejectsCancellationAndMissingDirectory()
    {
        // arrange
        await using var environment = new IntegrationTestEnvironment();
        var builder = new IntegrationHostBuilder().WithStarlightsApplication();

        // act
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
            builder.WithIsolatedApplicationStorageAsync(environment.DataDirectory, new CancellationToken(true)));
        await Assert.ThrowsExactlyAsync<DirectoryNotFoundException>(() =>
            builder.WithIsolatedApplicationStorageAsync(Path.Combine(environment.DataDirectory, "missing"), TestContext.CancellationToken));
    }

    [TestMethod]
    [DoNotParallelize] // Mutates process-wide OTEL environment variables.
    [DataRow("OTEL_EXPORTER_OTLP_TRACES_ENDPOINT")]
    [DataRow("OTEL_EXPORTER_OTLP_TRACES_PROTOCOL")]
    [DataRow("OTEL_EXPORTER_OTLP_METRICS_ENDPOINT")]
    [DataRow("OTEL_EXPORTER_OTLP_METRICS_PROTOCOL")]
    [DataRow("OTEL_EXPORTER_OTLP_LOGS_ENDPOINT")]
    [DataRow("OTEL_EXPORTER_OTLP_LOGS_PROTOCOL")]
    public void AspireDashboard_SignalSpecificSetting_RejectsWithoutChangingEnvironment(string setting)
    {
        // arrange
        var original = Environment.GetEnvironmentVariable(setting);
        Environment.SetEnvironmentVariable(setting, "conflict");
        try
        {
            var builder = new IntegrationHostBuilder().WithStarlightsApplication()
                .WithTelemetryEnvironment(telemetry => telemetry.WithAspireDashboard());

            // act
            var exception = Assert.ThrowsExactly<InvalidOperationException>(() => builder.Build());

            // assert
            exception.Message.Should().Contain(setting);
            Environment.GetEnvironmentVariable(setting).Should().Be("conflict");
        }
        finally
        {
            Environment.SetEnvironmentVariable(setting, original);
        }
    }

    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        public System.Collections.Concurrent.ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName)
        {
            return new RecordingLogger(Messages);
        }

        public void Dispose()
        {
        }

        private sealed class RecordingLogger(System.Collections.Concurrent.ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull
            {
                return null;
            }

            public bool IsEnabled(LogLevel logLevel)
            {
                return true;
            }

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
                Exception? exception, Func<TState, Exception?, string> formatter)
            {
                messages.Enqueue(formatter(state, exception));
            }
        }
    }

    private IntegrationHostBuilder CreateHostBuilder(IntegrationTestEnvironment environment)
    {
        return new IntegrationHostBuilder().WithStarlightsApplication()
            .WithDriverAssemblies(typeof(IntegrationHostEnvironmentTests).Assembly)
            .WithTestContext(TestContext)
            .WithTestEnvironment(environment)
            .WithRealAuthentication()
            .ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<IdentityContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<IdentityContext>>();
                services.AddDbContext<IdentityContext>((provider, options) =>
                {
                    var directory = provider.GetRequiredService<IntegrationHostOptions>().DataDirectory
                        ?? throw new InvalidOperationException("The integration data directory is missing.");
                    options.UseSqlite($"Data Source={Path.Combine(directory, "identity.db")};Pooling=False");
                });
            });
    }

    private static void AssertEnvironment(IntegrationHost host, IntegrationTestEnvironment environment)
    {
        var options = host.Services.GetRequiredService<IntegrationHostOptions>();
        options.UniqueIntegrationIdentifier.Should().Be(environment.UniqueIntegrationIdentifier);
        options.DataDirectory.Should().Be(environment.DataDirectory);
    }

    private static async Task InitializeIdentityDatabase(IntegrationHost host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<IdentityContext>();
        await context.Database.EnsureCreatedAsync(host.CancellationToken);
    }

    private static async Task<HttpResponseMessage> SignIn(HttpClient browser, CancellationToken cancellationToken)
    {
        var antiforgery = await browser.GetFromJsonAsync<AntiforgeryResponse>(
            "/api/identity/antiforgery", cancellationToken)
            ?? throw new InvalidOperationException("The antiforgery response is missing.");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/identity/sign-in")
        {
            Content = JsonContent.Create(new SignInRequest { Username = "owner", Password = _password })
        };
        request.Headers.Add(antiforgery.HeaderName, antiforgery.RequestToken);
        return await browser.SendAsync(request, cancellationToken);
    }

    /// <summary>
    /// Holds a SQLite file in the test data directory and releases it only after a stop delay.
    /// </summary>
    private sealed class SlowStoppingStorageService(string databasePath, TimeSpan stopDelay) : BackgroundService
    {
        private readonly TaskCompletionSource _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Opened => _opened.Task;

        public bool Released { get; private set; }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await using (var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False"))
            {
                await connection.OpenAsync(CancellationToken.None);
                await using (var command = connection.CreateCommand())
                {
                    command.CommandText = "CREATE TABLE stored(value INTEGER)";
                    await command.ExecuteNonQueryAsync(CancellationToken.None);
                }

                _opened.SetResult();
                try
                {
                    await Task.Delay(Timeout.Infinite, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                }

                await Task.Delay(stopDelay, CancellationToken.None);
            }

            Released = true;
        }
    }
}

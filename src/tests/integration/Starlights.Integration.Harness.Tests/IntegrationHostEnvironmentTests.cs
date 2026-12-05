using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
    public async Task DefaultHostClient_RetainsTestAuthentication()
    {
        var builder = new IntegrationHostBuilder()
            .WithDriverAssemblies(typeof(IntegrationHostEnvironmentTests).Assembly)
            .WithTestContext(TestContext);
        await using var host = builder.Build();
        using var client = host.CreateClient();

        using var response = await client.GetAsync("/api/identity/session", host.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK,
            await response.Content.ReadAsStringAsync(host.CancellationToken));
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
            var builder = new IntegrationHostBuilder()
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

    private IntegrationHostBuilder CreateHostBuilder(IntegrationTestEnvironment environment)
    {
        return new IntegrationHostBuilder()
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
}

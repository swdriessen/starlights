using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Exporter;
using OpenTelemetry.Trace;
using Starlights.Integration.Extensions;
using Starlights.Modules.Identity.Data;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class IntegrationTelemetryEnvironmentTests(TestContext testContext)
{
    [TestMethod]
    public void DuplicateTelemetryAttachment_RejectsConflictingConfiguration()
    {
        // arrange
        var services = new ServiceCollection();
        services.ConfigureIntegrationTelemetry(new IntegrationTelemetryEnvironment());
        var conflicting = new IntegrationTelemetryEnvironmentBuilder()
            .WithEntityFrameworkCoreInstrumentation().Build();

        // act
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() =>
            services.ConfigureIntegrationTelemetry(conflicting));

        // assert
        exception.Message.Should().Contain("already configured");
    }

    [TestMethod]
    public async Task DefaultTelemetry_TwoHostsExecuteSqlWithoutEfSpans()
    {
        // arrange
        var telemetry = new IntegrationTelemetryEnvironment();
        var builder = CreateHostBuilder().WithTelemetryEnvironment(telemetry);
        await using var first = builder.Build();
        await using var second = builder.Build();
        var firstProvider = first.Services.GetRequiredService<TracerProvider>();
        var secondProvider = second.Services.GetRequiredService<TracerProvider>();
        var context = CreateTraceContext();
        var commands = new ConcurrentQueue<Activity>();
        using var listener = ObserveCommands(context.TraceId, commands);

        // act
        await ExecuteSqlCommand(context);
        await first.DisposeAsync();
        await ExecuteSqlCommand(context);

        // assert
        commands.Should().BeEmpty();
        firstProvider.Should().NotBeSameAs(secondProvider);
    }

    [TestMethod]
    [DoNotParallelize] // Enables process-wide production EF instrumentation.
    public async Task EntityFrameworkOptIn_UsesProductionCommandEnrichment()
    {
        // arrange
        await using var host = CreateHostBuilder()
            .WithTelemetryEnvironment(telemetry => telemetry.WithEntityFrameworkCoreInstrumentation())
            .Build();
        var context = CreateTraceContext();
        var commands = new ConcurrentQueue<Activity>();
        using var listener = ObserveCommands(context.TraceId, commands);

        // act
        await ExecuteSqlCommand(context);

        // assert
        commands.Should().NotBeEmpty();
        commands.Should().OnlyContain(command => command.DisplayName == "Database.Command"
            && command.TraceId == context.TraceId
            && command.TagObjects.All(tag => tag.Key == "db.system" || tag.Key == "db.system.name"));
    }

    [TestMethod]
    [DoNotParallelize] // Enables process-wide production EF instrumentation.
    public async Task FailedCommand_IsTracedWithoutTheDatabaseMessage()
    {
        // arrange
        await using var host = CreateHostBuilder()
            .WithTelemetryEnvironment(telemetry => telemetry.WithEntityFrameworkCoreInstrumentation())
            .Build();
        var context = CreateTraceContext();
        var commands = new ConcurrentQueue<Activity>();
        using var listener = ObserveCommands(context.TraceId, commands);

        // act
        await ExecuteFailingSqlCommand(context);

        // assert
        var command = commands.Should().ContainSingle().Subject;
        command.Status.Should().Be(ActivityStatusCode.Error);
        command.StatusDescription.Should().BeNull();
    }

    [TestMethod]
    [DoNotParallelize] // Captures process-wide console output.
    public async Task TelemetrySnapshot_HostsOwnProcessorsAndDisposalIndependently()
    {
        // arrange
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var previous = Console.Out;
        Console.SetOut(TextWriter.Synchronized(output));
        try
        {
            var telemetryBuilder = new IntegrationTelemetryEnvironmentBuilder()
                .WithConsoleActivityProcessor();
            var withConsole = telemetryBuilder.Build();
            var withoutConsole = telemetryBuilder.WithConsoleActivityProcessor(false).Build();
            await using var first = CreateHostBuilder().WithTelemetryEnvironment(withConsole).Build();
            await using var second = CreateHostBuilder().WithTelemetryEnvironment(withConsole).Build();
            await using var silent = CreateHostBuilder().WithTelemetryEnvironment(withoutConsole).Build();
            var firstProvider = first.Services.GetRequiredService<TracerProvider>();
            var secondProvider = second.Services.GetRequiredService<TracerProvider>();
            using var source = new ActivitySource("Starlights.Modules.Identity");

            // act
            using (var activity = source.StartActivity("Character.Telemetry.Before", ActivityKind.Internal, CreateTraceContext()))
            {
                Assert.IsNotNull(activity);
            }
            await first.DisposeAsync();
            using (var activity = source.StartActivity("Character.Telemetry.After", ActivityKind.Internal, CreateTraceContext()))
            {
                Assert.IsNotNull(activity);
            }
            await using var rebuilt = CreateHostBuilder().WithTelemetryEnvironment(withConsole).Build();
            using (var activity = source.StartActivity("Character.Telemetry.Rebuilt", ActivityKind.Internal, CreateTraceContext()))
            {
                Assert.IsNotNull(activity);
            }
            await second.DisposeAsync();
            await rebuilt.DisposeAsync();
            using (var activity = source.StartActivity("Character.Telemetry.Silent", ActivityKind.Internal, CreateTraceContext()))
            {
                Assert.IsNotNull(activity);
            }

            // assert
            firstProvider.Should().NotBeSameAs(secondProvider);
            var lines = output.ToString().Split(Environment.NewLine);
            lines.Count(line => line.Contains(">>>> Character.Telemetry.Before |", StringComparison.Ordinal)).Should().Be(2);
            lines.Count(line => line.Contains(">>>> Character.Telemetry.After |", StringComparison.Ordinal)).Should().Be(1);
            lines.Count(line => line.Contains(">>>> Character.Telemetry.Rebuilt |", StringComparison.Ordinal)).Should().Be(2);
            lines.Should().NotContain(line => line.Contains("Character.Telemetry.Silent |", StringComparison.Ordinal));
        }
        finally
        {
            Console.SetOut(previous);
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void StandaloneTracing_ExportsUsingConfiguredEndpointAndAspireProtocol(bool aspire)
    {
        // arrange
        using var transport = new RecordingExportHandler();
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] = "http://localhost:12345/base/";
        builder.Configuration["OTEL_EXPORTER_OTLP_PROTOCOL"] = "http/protobuf";
        builder.Services.PostConfigureAll<OtlpExporterOptions>(options =>
            options.HttpClientFactory = () => new HttpClient(transport, disposeHandler: false));
        builder.Services.ConfigureIntegrationTelemetry(new IntegrationTelemetryEnvironmentBuilder()
            .WithAspireDashboard(aspire).Build());
        using var host = builder.Build();
        var provider = host.Services.GetRequiredService<TracerProvider>();
        using var source = new ActivitySource("Starlights.Modules.Identity");

        // act
        using (var activity = source.StartActivity("Character.Telemetry.Export", ActivityKind.Internal, CreateTraceContext()))
        {
            Assert.IsNotNull(activity);
        }
        provider.ForceFlush().Should().BeTrue();

        // assert
        transport.Requests.Should().NotBeEmpty();
        var endpoint = aspire
            ? new Uri("http://localhost:4317/opentelemetry.proto.collector.trace.v1.TraceService/Export")
            : new Uri("http://localhost:12345/base/v1/traces");
        transport.Requests.Should().OnlyContain(request => request.Endpoint == endpoint
            && request.ContentType == (aspire ? "application/grpc" : "application/x-protobuf"));
    }

    private IntegrationHostBuilder CreateHostBuilder()
    {
        return new IntegrationHostBuilder().WithStarlightsApplication()
            .WithDriverAssemblies(typeof(IntegrationTelemetryEnvironmentTests).Assembly)
            .WithTestContext(testContext);
    }

    private static ActivityContext CreateTraceContext()
    {
        return new ActivityContext(ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(),
            ActivityTraceFlags.Recorded);
    }

    private static ActivityListener ObserveCommands(ActivityTraceId traceId, ConcurrentQueue<Activity> commands)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "OpenTelemetry.Instrumentation.EntityFrameworkCore",
            ActivityStopped = activity =>
            {
                if (activity.TraceId == traceId)
                {
                    commands.Enqueue(activity);
                }
            }
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private async Task ExecuteSqlCommand(ActivityContext context)
    {
        using var source = new ActivitySource("Starlights.Modules.Identity");
        using var operation = source.StartActivity("Character.Telemetry.Command", ActivityKind.Internal, context);
        Assert.IsNotNull(operation);
        await using var database = new IdentityContext(new DbContextOptionsBuilder<IdentityContext>()
            .UseSqlite("Data Source=:memory:;Pooling=False").Options);
        await database.Database.OpenConnectionAsync(testContext.CancellationToken);
        await database.Database.ExecuteSqlRawAsync("CREATE TABLE telemetry_probe (id INTEGER)", testContext.CancellationToken);
        var inserted = await database.Database.ExecuteSqlRawAsync(
            "INSERT INTO telemetry_probe VALUES (1)", testContext.CancellationToken);
        inserted.Should().Be(1);
    }

    private async Task ExecuteFailingSqlCommand(ActivityContext context)
    {
        using var source = new ActivitySource("Starlights.Modules.Identity");
        using var operation = source.StartActivity("Character.Telemetry.Command", ActivityKind.Internal, context);
        await using var database = new IdentityContext(new DbContextOptionsBuilder<IdentityContext>()
            .UseSqlite("Data Source=:memory:;Pooling=False").Options);
        var query = () => database.Database.ExecuteSqlRawAsync("DELETE FROM \"player@example.test\"", testContext.CancellationToken);
        await query.Should().ThrowAsync<Exception>().WithMessage("*player@example.test*");
    }

    private sealed class RecordingExportHandler : HttpMessageHandler
    {
        public ConcurrentQueue<(Uri Endpoint, string? ContentType)> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(Send(request, cancellationToken));
        }

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var endpoint = request.RequestUri ?? throw new InvalidOperationException("The OTLP request has no endpoint.");
            var contentType = request.Content?.Headers.ContentType?.MediaType;
            Requests.Enqueue((endpoint, contentType));
            var grpc = contentType == "application/grpc";
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Version = request.Version,
                Content = new ByteArrayContent(grpc ? [0, 0, 0, 0, 0] : [])
            };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue(
                grpc ? "application/grpc" : "application/x-protobuf");
            if (grpc)
            {
                response.Headers.Add("grpc-status", "0");
            }

            return response;
        }
    }
}

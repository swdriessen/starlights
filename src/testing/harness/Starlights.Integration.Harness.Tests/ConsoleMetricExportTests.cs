using System.Diagnostics.Metrics;
using System.Globalization;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using Starlights.Integration.Extensions;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
[DoNotParallelize] // Captures process-wide console output and metric streams.
public sealed class ConsoleMetricExportTests(TestContext testContext)
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ConsoleMetrics_ExportsOnlyApprovedCumulativeRevisionCountsWhenEnabled(bool enabled)
    {
        // arrange
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var previous = Console.Out;
        Console.SetOut(TextWriter.Synchronized(output));
        try
        {
            var builder = new IntegrationHostBuilder().WithStarlightsApplication()
                .WithDriverAssemblies(typeof(ConsoleMetricExportTests).Assembly)
                .WithTestContext(testContext)
                .ConfigureServices(services => services.AddOpenTelemetry()
                    .WithMetrics(metrics => metrics.AddMeter("Starlights.Private")));
            if (enabled)
            {
                builder.WithTelemetryEnvironment(telemetry => telemetry.WithConsoleMetricExporter());
            }

            await using var host = builder.Build();
            var provider = host.Services.GetRequiredService<MeterProvider>();
            using var meter = new Meter("Starlights.Modules.Characters");
            using var otherMeter = new Meter("Starlights.Private");
            var revisions = meter.CreateCounter<long>("starlights.character.revisions");
            var direct = new KeyValuePair<string, object?>("character.edit.origin", "direct");
            var preview = new KeyValuePair<string, object?>("character.edit.origin", "preview");

            // act
            revisions.Add(1, direct);
            revisions.Add(2, direct);
            revisions.Add(4, preview);
            revisions.Add(11);
            revisions.Add(13, new KeyValuePair<string, object?>("character.id", "private-character"));
            revisions.Add(17, direct, new KeyValuePair<string, object?>("character.id", "private-character"));
            revisions.Add(19, new KeyValuePair<string, object?>("character.edit.origin", "private-origin"));
            meter.CreateCounter<long>("starlights.private.value").Add(23, direct);
            otherMeter.CreateCounter<long>("starlights.character.revisions").Add(29, direct);
            provider.ForceFlush().Should().BeTrue();
            var firstCollection = output.ToString();
            revisions.Add(2, direct);
            provider.ForceFlush().Should().BeTrue();

            // assert
            host.Services.GetRequiredService<IntegrationTelemetryEnvironment>().UseConsoleMetricExporter.Should().Be(enabled);
            if (enabled)
            {
                firstCollection.Should().Contain("cumulative_count=3 character.edit.origin=direct");
                firstCollection.Should().Contain("cumulative_count=4 character.edit.origin=preview");
                output.ToString().Should().Contain("cumulative_count=5 character.edit.origin=direct");
                var metricLines = output.ToString().Split(Environment.NewLine)
                    .Where(line => line.Contains(" MET]", StringComparison.Ordinal)).ToArray();
                metricLines.Should().OnlyContain(line =>
                    line.EndsWith("cumulative_count=3 character.edit.origin=direct", StringComparison.Ordinal)
                    || line.EndsWith("cumulative_count=5 character.edit.origin=direct", StringComparison.Ordinal)
                    || line.EndsWith("cumulative_count=4 character.edit.origin=preview", StringComparison.Ordinal));
            }
            else
            {
                output.ToString().Should().NotContain(" MET]");
            }

            output.ToString().Should().NotContain("private-character").And.NotContain("private-origin")
                .And.NotContain("starlights.private.value").And.NotContain("meter=Starlights.Private");
        }
        finally
        {
            Console.SetOut(previous);
        }
    }

    [TestMethod]
    public async Task ConsoleMetrics_ExcludesAnUnexpectedMetricType()
    {
        // arrange
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var previous = Console.Out;
        Console.SetOut(TextWriter.Synchronized(output));
        try
        {
            var builder = new IntegrationHostBuilder().WithStarlightsApplication()
                .WithDriverAssemblies(typeof(ConsoleMetricExportTests).Assembly)
                .WithTestContext(testContext)
                .WithTelemetryEnvironment(telemetry => telemetry.WithConsoleMetricExporter());
            await using var host = builder.Build();
            var provider = host.Services.GetRequiredService<MeterProvider>();
            using var meter = new Meter("Starlights.Modules.Characters");
            var histogram = meter.CreateHistogram<long>("starlights.character.revisions");

            // act
            histogram.Record(1, new KeyValuePair<string, object?>("character.edit.origin", "direct"));
            provider.ForceFlush().Should().BeTrue();

            // assert
            output.ToString().Should().NotContain(" MET]");
        }
        finally
        {
            Console.SetOut(previous);
        }
    }
}

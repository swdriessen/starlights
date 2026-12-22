using System.Diagnostics;
using System.Text.Json;

namespace Starlights.Cli.Tests;

[TestClass]
public sealed class CommandLineTests
{
    private readonly TestContext _testContext;

    public CommandLineTests(TestContext testContext)
    {
        _testContext = testContext;
    }

    [TestMethod]
    [DataRow("", "verify", "scan")]
    [DataRow("-h", "verify", "scan")]
    [DataRow("--help", "verify", "scan")]
    [DataRow("verify -h", "smoke", "verify")]
    [DataRow("verify --help", "smoke", "verify")]
    [DataRow("verify smoke -h", "--slow-mo", "--video")]
    [DataRow("verify smoke --help", "--slow-mo", "--video")]
    [DataRow("verify smoke2 -h", "--slow-mo", "--video")]
    [DataRow("verify smoke2 --help", "--slow-mo", "--video")]
    [DataRow("scan -h", "--since-days", "--benchmark")]
    [DataRow("scan --help", "--topic", "slow-tests")]
    public async Task Help_DisplaysCommandsAndOptionsWithoutStartingWork(string arguments, string first, string second)
    {
        // act
        var (exitCode, output, error) = await RunAsync(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        // assert
        Assert.AreEqual(0, exitCode, error);
        Assert.Contains(first, output);
        Assert.Contains(second, output);
        Assert.AreEqual(string.Empty, error);
    }

    [TestMethod]
    [DataRow("scan --since-days 0")]
    [DataRow("scan --no-tests --benchmark run")]
    [DataRow("scan --topic unknown")]
    [DataRow("scan --topic")]
    [DataRow("verify smoke --slow-mo 5001")]
    [DataRow("verify smoke --slow-mo invalid")]
    [DataRow("verify smoke --unknown")]
    [DataRow("verify smoke2 --slow-mo 5001")]
    [DataRow("verify smoke2 --unknown")]
    public async Task InvalidArguments_ReturnJsonAndExitTwo(string arguments)
    {
        // act
        var (exitCode, output, error) = await RunAsync(arguments.Split(' '));

        // assert
        Assert.AreEqual(2, exitCode);
        Assert.Contains("\"status\":\"invalid-arguments\"", output);
        Assert.AreNotEqual(string.Empty, error);
    }

    [TestMethod]
    [DataRow("slow-tests", "slow-test")]
    [DataRow("performance", "slow-test-module")]
    public async Task Scan_TopicLimitsSignalsAndUnrelatedDetectorSteps(string topic, string kind)
    {
        // arrange
        var root = Directory.CreateTempSubdirectory("scoped-scan-").FullName;
        try
        {
            var benchmark = Directory.CreateDirectory(Path.Combine(root, "benchmark")).FullName;
            var outputDirectory = Path.Combine(root, "report");
            await File.WriteAllTextAsync(Path.Combine(benchmark, "build.log"), "", _testContext.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(benchmark, "run.json"), """
                {
                  "SchemaVersion": 1, "Status": "Passed",
                  "Build": { "ExitCode": 0, "Seconds": 1 }, "Test": { "Seconds": 3 },
                  "Tests": [
                    { "Module": "Example.Tests", "Class": "Example", "Name": "Slow", "Seconds": 2, "Outcome": "Passed" },
                    { "Module": "Example.Tests", "Class": "Example", "Name": "Skipped", "Seconds": 0, "Outcome": "Skipped" }
                  ],
                  "Modules": [{ "Name": "Example.Tests", "Seconds": 3 }]
                }
                """, _testContext.CancellationToken);

            // act
            var (exitCode, output, error) = await RunAsync(["scan", "--topic", topic, "--benchmark", benchmark, "--output", outputDirectory]);

            // assert
            Assert.AreEqual(0, exitCode, error);
            using var result = JsonDocument.Parse(output);
            Assert.AreEqual("completed", result.RootElement.GetProperty("status").GetString());
            using var report = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(outputDirectory, "scan.json"), _testContext.CancellationToken));
            var signals = report.RootElement.GetProperty("signals").EnumerateArray().ToArray();
            Assert.HasCount(1, signals);
            Assert.AreEqual(topic, signals[0].GetProperty("topic").GetString());
            Assert.AreEqual(kind, signals[0].GetProperty("kind").GetString());
            var counts = report.RootElement.GetProperty("counts").EnumerateObject().ToArray();
            Assert.HasCount(1, counts);
            Assert.AreEqual(topic, counts[0].Name);
            var steps = report.RootElement.GetProperty("steps").EnumerateArray().Select(step => step.GetProperty("name").GetString()).ToArray();
            Assert.DoesNotContain("markdown-links", steps);
            Assert.DoesNotContain("frontend-lint", steps);
            Assert.DoesNotContain("git-history", steps);
            var summary = await File.ReadAllTextAsync(Path.Combine(outputDirectory, "scan.md"), _testContext.CancellationToken);
            Assert.Contains($"## {topic}", summary);
            Assert.DoesNotContain("## obsolete-tests", summary);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    [DataRow("documentation", "markdown-links", "source-markers")]
    [DataRow("code-quality", "source-markers", "markdown-links")]
    [DataRow("test-coverage-gaps", "git-history", "markdown-links")]
    [DataRow("dependency-hygiene", "dependencies", "markdown-links")]
    public async Task Scan_SelectedTopicRunsItsDetectorsOnly(string topic, string expectedStep, string excludedStep)
    {
        // arrange
        var root = Directory.CreateTempSubdirectory("scoped-detectors-").FullName;
        try
        {
            var benchmark = Directory.CreateDirectory(Path.Combine(root, "benchmark")).FullName;
            var outputDirectory = Path.Combine(root, "report");
            await File.WriteAllTextAsync(Path.Combine(benchmark, "build.log"), "", _testContext.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(benchmark, "run.json"), """
                { "SchemaVersion": 1, "Status": "Passed", "Build": { "ExitCode": 0 }, "Test": {} }
                """, _testContext.CancellationToken);

            // act
            var (exitCode, _, error) = await RunAsync(["scan", "--topic", topic, "--benchmark", benchmark, "--output", outputDirectory]);

            // assert
            Assert.AreEqual(0, exitCode, error);
            using var report = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(outputDirectory, "scan.json"), _testContext.CancellationToken));
            var steps = report.RootElement.GetProperty("steps").EnumerateArray().Select(step => step.GetProperty("name").GetString()).ToArray();
            Assert.Contains(expectedStep, steps);
            Assert.DoesNotContain(excludedStep, steps);
            foreach (var signal in report.RootElement.GetProperty("signals").EnumerateArray())
            {
                Assert.AreEqual(topic, signal.GetProperty("topic").GetString());
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(typeof(SmokeOptions).Assembly.Location);
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Failed to start the CLI.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await output, await error);
    }
}

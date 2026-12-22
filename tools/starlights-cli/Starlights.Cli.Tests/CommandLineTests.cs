using System.Diagnostics;
using System.Globalization;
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
    [DataRow("verify smoke -h", "--no-video", "--resolution")]
    [DataRow("verify smoke --help", "--slow-mo", "--resolution")]
    [DataRow("verify smoke2 -h", "--no-video", "--resolution")]
    [DataRow("verify smoke2 --help", "--slow-mo", "--resolution")]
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
    [DataRow("verify smoke --resolution")]
    [DataRow("verify smoke --resolution 480")]
    [DataRow("verify smoke --resolution invalid")]
    [DataRow("verify smoke --human")]
    [DataRow("verify smoke --video")]
    [DataRow("verify smoke --unknown")]
    [DataRow("verify smoke2 --slow-mo 5001")]
    [DataRow("verify smoke2 --resolution 0")]
    [DataRow("verify smoke2 --human")]
    [DataRow("verify smoke2 --video")]
    [DataRow("verify smoke2 --unknown")]
    public async Task InvalidArguments_ReturnJsonAndExitTwo(string arguments)
    {
        // act
        var (exitCode, output, error) = await RunAsync(arguments.Split(' '), Path.GetTempPath());

        // assert
        Assert.AreEqual(2, exitCode);
        Assert.Contains("\"status\":\"invalid-arguments\"", output);
        Assert.AreNotEqual(string.Empty, error);
    }

    [TestMethod]
    [DataRow("smoke")]
    [DataRow("smoke2")]
    public async Task Verify_WhenResourceIsLocked_WritesResultToTimestampedSessionDirectory(string command)
    {
        // arrange
        var root = Directory.CreateTempSubdirectory("verification-output-").FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "Starlights.slnx"), "", _testContext.CancellationToken);
            var appHost = Directory.CreateDirectory(Path.Combine(root, "src", "aspire", "Starlights.AppHost")).FullName;
            await File.WriteAllTextAsync(Path.Combine(appHost, "Starlights.AppHost.csproj"), "", _testContext.CancellationToken);
            var work = Directory.CreateDirectory(Path.Combine(root, ".agent-work")).FullName;
            var lockPath = Path.Combine(work, "verification-smoke.lock");
            await File.WriteAllTextAsync(lockPath, "existing lock", _testContext.CancellationToken);
            var started = DateTime.UtcNow;

            // act
            var (exitCode, output, error) = await RunAsync(["verify", command], root);
            var ended = DateTime.UtcNow;

            // assert
            Assert.AreEqual(1, exitCode, error);
            using var result = JsonDocument.Parse(output);
            var sessionId = result.RootElement.GetProperty("sessionId").GetString();
            Assert.IsTrue(Guid.TryParse(sessionId, out _), "The result must retain its full GUID session ID.");
            var directory = Assert.ContainsSingle(Directory.GetDirectories(Path.Combine(root, "artifacts", "verification")));
            var folderName = Path.GetFileName(directory);
            Assert.HasCount(53, folderName);
            Assert.EndsWith("-" + sessionId, folderName);
            var timestamp = DateTime.ParseExact(folderName[..16], "yyyyMMdd'T'HHmmss'Z'",
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
            Assert.IsInRange(started.AddSeconds(-1), ended, timestamp);
            Assert.AreEqual(output.Trim(), (await File.ReadAllTextAsync(Path.Combine(directory, "result.json"), _testContext.CancellationToken)).Trim());
            Assert.AreEqual("existing lock", await File.ReadAllTextAsync(lockPath, _testContext.CancellationToken));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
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

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(string[] arguments, string? workingDirectory = null)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = workingDirectory ?? Environment.CurrentDirectory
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

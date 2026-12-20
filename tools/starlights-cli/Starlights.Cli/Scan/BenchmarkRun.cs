using System.Text.Json;

namespace Starlights.Cli.Scan;

/// <summary>Reads a run.json written by tools/diagnostics/benchmark-tests.ps1 (schema version 1).</summary>
internal static class BenchmarkRun
{
    internal const double SlowTestSeconds = 1.0;
    private const int _maxSlowTests = 25;
    private const int _maxSlowModules = 10;

    internal static BenchmarkResult Read(string runJson)
    {
        using var document = JsonDocument.Parse(runJson);
        var run = document.RootElement;
        if (run.GetProperty("SchemaVersion").GetInt32() != 1)
        {
            throw new InvalidOperationException("Unsupported benchmark run.json schema.");
        }
        var build = run.GetProperty("Build");
        var error = run.TryGetProperty("Error", out var message) && message.ValueKind == JsonValueKind.String ? message.GetString() : null;
        return new BenchmarkResult(
            Number(build, "ExitCode") == 0,
            Number(build, "Seconds"),
            Number(run.GetProperty("Test"), "Seconds"),
            run.GetProperty("Status").GetString() == "Passed",
            error,
            Items(run, "Tests").Select(ReadTest).ToArray(),
            Items(run, "Modules").Select(module => new BenchmarkModule(
                module.GetProperty("Name").GetString() ?? "", module.GetProperty("Seconds").GetDouble())).ToArray());
    }

    internal static IEnumerable<ScanSignal> Signals(BenchmarkResult run)
    {
        var slowTests = run.Tests
            .Where(test => test.Outcome == "Passed" && test.Seconds >= SlowTestSeconds)
            .OrderByDescending(test => test.Seconds)
            .Take(_maxSlowTests)
            .Select(test => new ScanSignal(ScanTopics.SlowTests, "slow-test", test.FullName, Math.Round(test.Seconds, 3),
                $"Module {test.Module}; duration in seconds from TRX."));
        var skippedTests = run.Tests
            .Where(test => test.Outcome == "Skipped")
            .Select(test => new ScanSignal(ScanTopics.ObsoleteTests, "skipped-test", test.FullName, 1,
                $"Module {test.Module}; not executed in the benchmark run."));
        var slowModules = run.Modules
            .OrderByDescending(module => module.Seconds)
            .Take(_maxSlowModules)
            .Select(module => new ScanSignal(ScanTopics.Performance, "slow-test-module", module.Name, Math.Round(module.Seconds, 3),
                "Module elapsed seconds from TRX; compare with summary.md history before claiming a change."));
        return slowTests.Concat(skippedTests).Concat(slowModules);
    }

    private static BenchmarkTest ReadTest(JsonElement test)
    {
        return new BenchmarkTest(
            test.GetProperty("Module").GetString() ?? "",
            $"{test.GetProperty("Class").GetString()}.{test.GetProperty("Name").GetString()}",
            test.GetProperty("Seconds").GetDouble(),
            test.GetProperty("Outcome").GetString() ?? "");
    }

    // PowerShell's ConvertTo-Json can collapse a single-element array into an object.
    private static JsonElement[] Items(JsonElement run, string name)
    {
        if (!run.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return [];
        }
        return value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().ToArray() : [value];
    }

    private static double? Number(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;
    }
}

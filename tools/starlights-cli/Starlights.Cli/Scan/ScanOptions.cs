using System.Globalization;

namespace Starlights.Cli.Scan;

internal sealed record ScanOptions(string Baseline, string? BenchmarkDirectory, int SinceDays, bool Dependencies, string? OutputDirectory)
{
    internal const string RunTests = "tests";
    internal const string BuildOnly = "build";
    internal const string ReuseBenchmark = "benchmark";

    internal const string Help = """
        Usage: dotnet starlights scan [--no-tests | --benchmark <run-directory>] [--since-days <1-365>]
                                      [--dependencies] [--output <directory>]
        Collects deterministic improvement signals for the starlights-scout skill.
        Default: builds and runs the full .NET suite via tools\diagnostics\benchmark-tests.ps1 (PowerShell 7.2+).
        --no-tests: build only; test timing and skipped-test signals are omitted.
        --benchmark: reuse an existing artifacts\test-benchmarks run instead of building and testing.
        --since-days: git history window for churn and changed-without-tests signals (default 14).
        --dependencies: also query NuGet and npm for outdated and vulnerable packages (network access).
        --output: report directory relative to the current directory (default artifacts\scout\<id>);
                  inside the checkout it must be Git-ignored.
        Writes scan.json and scan.md. Results are JSON on stdout; progress is written to stderr.
        Status: completed, baseline-failed (red build/tests), incomplete (tests produced no result) or failed.
        Exit codes: 0 completed, 1 other statuses, 2 invalid arguments, 130 interrupted.
        """;

    internal static ScanOptions Parse(string[] args)
    {
        if (args is not ["scan", ..])
        {
            throw new ArgumentException("Expected 'scan'. Use --help for usage.");
        }

        var baseline = RunTests;
        string? benchmark = null;
        var sinceDays = 14;
        var dependencies = false;
        string? output = null;
        for (var index = 1; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--no-tests":
                    baseline = SelectBaseline(baseline, BuildOnly);
                    break;
                case "--benchmark":
                    baseline = SelectBaseline(baseline, ReuseBenchmark);
                    benchmark = RequireValue(args, ++index, "--benchmark requires a run directory.");
                    break;
                case "--since-days":
                    sinceDays = ParseDays(RequireValue(args, ++index, "--since-days requires an integer from 1 to 365."));
                    break;
                case "--dependencies":
                    dependencies = true;
                    break;
                case "--output":
                    output = RequireValue(args, ++index, "--output requires a directory.");
                    break;
                default:
                    throw new ArgumentException($"Unknown option: {args[index]}. Use --help for usage.");
            }
        }
        return new ScanOptions(baseline, benchmark, sinceDays, dependencies, output);
    }

    private static string SelectBaseline(string current, string requested)
    {
        if (current != RunTests)
        {
            throw new ArgumentException("--no-tests and --benchmark cannot be combined.");
        }
        return requested;
    }

    private static string RequireValue(string[] args, int index, string error)
    {
        if (index >= args.Length || args[index].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException(error);
        }
        return args[index];
    }

    private static int ParseDays(string value)
    {
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var days) || days is < 1 or > 365)
        {
            throw new ArgumentException("--since-days requires an integer from 1 to 365.");
        }
        return days;
    }
}

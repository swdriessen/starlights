namespace Starlights.Cli.Scan;

internal sealed record ScanOptions(string Baseline, string? BenchmarkDirectory, int SinceDays, bool Dependencies, string? OutputDirectory, string? Topic = null)
{
    internal const string RunTests = "tests";
    internal const string BuildOnly = "build";
    internal const string ReuseBenchmark = "benchmark";
}

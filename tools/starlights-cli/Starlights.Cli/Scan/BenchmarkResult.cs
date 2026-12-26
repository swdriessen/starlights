namespace Starlights.Cli.Scan;

internal sealed record BenchmarkResult(
    bool BuildPassed,
    double? BuildSeconds,
    double? TestSeconds,
    bool Passed,
    string? Error,
    IReadOnlyList<BenchmarkTest> Tests,
    IReadOnlyList<BenchmarkModule> Modules);

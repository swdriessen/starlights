namespace Starlights.Cli.Scan;

internal sealed record BenchmarkTest(string Module, string FullName, double Seconds, string Outcome);

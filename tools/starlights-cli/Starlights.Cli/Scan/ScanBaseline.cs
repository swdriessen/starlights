using System.Text.Json.Serialization;

namespace Starlights.Cli.Scan;

internal sealed class ScanBaseline
{
    internal const string Passed = "passed";
    internal const string Failed = "failed";
    internal const string NotRun = "not-run";

    public string Mode { get; set; } = ScanOptions.RunTests;
    public string Build { get; set; } = NotRun;
    public string Tests { get; set; } = NotRun;
    public double? BuildSeconds { get; set; }
    public double? TestSeconds { get; set; }
    public int? PassedTests { get; set; }
    public int? FailedTestCount { get; set; }
    public int? SkippedTests { get; set; }
    public List<string> FailedTests { get; } = [];
    public string? BenchmarkDirectory { get; set; }
    public string? Error { get; set; }

    /// <summary>Tests that did not run count as green only when the requester chose a build-only scan.</summary>
    [JsonIgnore]
    public bool IsGreen => Build == Passed && (Tests == Passed || (Tests == NotRun && Mode == ScanOptions.BuildOnly));
}

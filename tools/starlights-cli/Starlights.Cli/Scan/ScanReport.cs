using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Starlights.Cli.Scan;

internal sealed class ScanReport
{
    internal static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public int SchemaVersion => 1;
    public required string Id { get; init; }
    public required string SourcePath { get; init; }
    public required string OutputDirectory { get; init; }
    public string StartedUtc { get; } = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
    public string? Commit { get; set; }
    public bool? Dirty { get; set; }
    public required int SinceDays { get; init; }
    public string? Topic { get; init; }
    public string Status { get; set; } = "failed";
    public ScanBaseline Baseline { get; } = new();
    public List<ScanStep> Steps { get; } = [];
    public List<ScanSignal> Signals { get; } = [];

    public Dictionary<string, int> Counts => ScanTopics.All.Where(topic => Topic is null || topic == Topic).ToDictionary(
        topic => topic, topic => Signals.Count(signal => signal.Topic == topic));
}

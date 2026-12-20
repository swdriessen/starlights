namespace Starlights.Cli.Scan;

/// <summary>One deterministic observation. <see cref="Metric"/> is comparable only between signals of the same kind.</summary>
internal sealed record ScanSignal(string Topic, string Kind, string Location, double Metric, string Detail);

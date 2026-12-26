using System.Globalization;
using System.Text;

namespace Starlights.Cli.Scan;

internal static class ScanSummary
{
    private const int _rowsPerKind = 5;

    internal static string Write(ScanReport report)
    {
        var text = new StringBuilder();
        text.AppendLine("# Starlights scout scan");
        text.AppendLine();
        text.AppendLine($"- Status: {report.Status}");
        text.AppendLine($"- Commit: {report.Commit}{(report.Dirty == true ? " (dirty)" : "")}");
        text.AppendLine($"- Baseline: build {report.Baseline.Build}, tests {report.Baseline.Tests}"
            + (report.Baseline.PassedTests is null ? "" : $" ({report.Baseline.PassedTests} passed, {report.Baseline.FailedTestCount} failed, {report.Baseline.SkippedTests} skipped)"));
        if (report.Baseline.Error is not null)
        {
            text.AppendLine($"- Baseline error: {Cell(report.Baseline.Error)}");
        }
        if (report.Baseline.BenchmarkDirectory is not null)
        {
            text.AppendLine($"- Test timing history: {report.Baseline.BenchmarkDirectory}{Path.DirectorySeparatorChar}summary.md");
        }
        foreach (var failed in report.Baseline.FailedTests)
        {
            text.AppendLine($"- Failed test: {Cell(failed)}");
        }
        text.AppendLine();
        text.AppendLine("## Steps");
        text.AppendLine();
        text.AppendLine("| Step | Status | Detail |");
        text.AppendLine("| --- | --- | --- |");
        foreach (var step in report.Steps)
        {
            text.AppendLine($"| {step.Name} | {step.Status} | {Cell(step.Detail ?? "")} |");
        }
        foreach (var topic in report.Counts.Keys)
        {
            AppendTopic(text, topic, report.Signals.Where(signal => signal.Topic == topic).ToArray());
        }
        return text.ToString();
    }

    private static void AppendTopic(StringBuilder text, string topic, IReadOnlyCollection<ScanSignal> signals)
    {
        text.AppendLine();
        text.AppendLine($"## {topic} ({signals.Count})");
        text.AppendLine();
        if (signals.Count == 0)
        {
            text.AppendLine("No deterministic signals.");
            return;
        }
        text.AppendLine("| Kind | Location | Metric | Detail |");
        text.AppendLine("| --- | --- | --- | --- |");
        var rows = Rows(signals);
        foreach (var signal in rows)
        {
            text.AppendLine($"| {signal.Kind} | {Cell(signal.Location)} | {signal.Metric.ToString(CultureInfo.InvariantCulture)} | {Cell(signal.Detail)} |");
        }
        if (signals.Count > rows.Count)
        {
            text.AppendLine();
            text.AppendLine($"{signals.Count - rows.Count} more in scan.json.");
        }
    }

    /// <summary>Metrics are comparable only within a kind, so each kind keeps its own top rows; vulnerabilities lead.</summary>
    internal static IReadOnlyList<ScanSignal> Rows(IEnumerable<ScanSignal> signals)
    {
        return signals
            .GroupBy(signal => signal.Kind)
            .OrderByDescending(group => group.Key == "vulnerable-package")
            .ThenByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .SelectMany(group => group
                .OrderByDescending(signal => signal.Metric)
                .ThenBy(signal => signal.Location, StringComparer.Ordinal)
                .Take(_rowsPerKind))
            .ToArray();
    }

    private static string Cell(string value)
    {
        var cell = value.Replace("|", "\\|").Replace('\r', ' ').Replace('\n', ' ');
        return cell.Length > 200 ? cell[..197] + "..." : cell;
    }
}

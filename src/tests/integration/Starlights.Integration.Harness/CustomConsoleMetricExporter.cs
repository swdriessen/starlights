using OpenTelemetry;
using OpenTelemetry.Metrics;

namespace Starlights.Integration;

/// <summary>
/// Writes approved cumulative Character revision counts without private metric dimensions.
/// </summary>
internal sealed class CustomConsoleMetricExporter : BaseExporter<Metric>
{
    public override ExportResult Export(in Batch<Metric> batch)
    {
        var writtenOrigins = new HashSet<string>(StringComparer.Ordinal);
        foreach (var metric in batch)
        {
            if (metric.MeterName != "Starlights.Modules.Characters"
                || metric.Name != "starlights.character.revisions"
                || metric.MetricType != MetricType.LongSum)
            {
                continue;
            }

            foreach (ref readonly var point in metric.GetMetricPoints())
            {
                var origin = Origin(point);
                if (origin is null || !writtenOrigins.Add(origin))
                {
                    continue;
                }

                Console.WriteLine(FormattableString.Invariant(
                    $"[{DateTime.UtcNow:HH:mm:ss:fff} MET] starlights.character.revisions | meter=Starlights.Modules.Characters cumulative_count={point.GetSumLong()} character.edit.origin={origin}"));
            }
        }

        return ExportResult.Success;
    }

    private static string? Origin(in MetricPoint point)
    {
        string? origin = null;
        foreach (var tag in point.Tags)
        {
            if (origin is not null || tag.Key != "character.edit.origin"
                || tag.Value is not ("direct" or "preview"))
            {
                return null;
            }

            origin = (string)tag.Value;
        }

        return origin;
    }
}

using System.Diagnostics;
using OpenTelemetry;

namespace Starlights.Integration;

/// <summary>
/// Custom activity processor that outputs simplified telemetry information to console.
/// Shows safe operation labels, correlation identifiers and elapsed time.
/// </summary>
internal sealed class CustomConsoleActivityProcessor : BaseProcessor<Activity>
{
    public override void OnStart(Activity activity)
    {
        if (Label(activity) is { } label)
        {
            Console.WriteLine(FormattableString.Invariant(
                $"[{DateTime.UtcNow:HH:mm:ss:fff} ACT] >>>> {label} | source={activity.Source.Name} trace={activity.TraceId} span={activity.SpanId} parent={activity.ParentSpanId} kind={activity.Kind}"));
        }
    }

    public override void OnEnd(Activity activity)
    {
        if (Label(activity) is { } label)
        {
            Console.WriteLine(FormattableString.Invariant(
                $"[{DateTime.UtcNow:HH:mm:ss:fff} ACT] <<<< {label} | source={activity.Source.Name} trace={activity.TraceId} span={activity.SpanId} parent={activity.ParentSpanId} kind={activity.Kind} duration_ms={activity.Duration.TotalMilliseconds:F3} status={activity.Status}"));
        }
    }

    private static string? Label(Activity activity)
    {
        if (activity.Source.Name == "Microsoft.AspNetCore")
        {
            return "HTTP.Request";
        }

        if (activity.Source.Name == "OpenTelemetry.Instrumentation.EntityFrameworkCore")
        {
            return "Database.Command";
        }

        if (!activity.Source.Name.StartsWith("Starlights", StringComparison.Ordinal))
        {
            return null;
        }

        var name = activity.OperationName;
        return name.StartsWith("Character.", StringComparison.Ordinal)
            && name.All(character => char.IsAsciiLetterOrDigit(character) || character == '.')
            ? name : "Application.Operation";
    }
}
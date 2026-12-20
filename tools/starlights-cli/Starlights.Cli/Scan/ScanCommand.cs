using System.Text.Json;

namespace Starlights.Cli.Scan;

internal static class ScanCommand
{
    internal static async Task<int> RunAsync(string[] args)
    {
        ScanOptions options;
        try
        {
            options = ScanOptions.Parse(args);
        }
        catch (ArgumentException exception)
        {
            return InvalidArguments(exception);
        }

        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler interrupt = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };
        Console.CancelKeyPress += interrupt;
        try
        {
            var report = await RepositoryScan.RunAsync(options, cancellation.Token);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = report.Status,
                report = Path.Combine(report.OutputDirectory, "scan.json"),
                summary = Path.Combine(report.OutputDirectory, "scan.md"),
                baseline = report.Baseline,
                counts = report.Counts,
                failedSteps = report.Steps.Where(step => step.Status == "failed").Select(step => step.Name)
            }, ScanReport.JsonOptions));
            return report.Status == "completed" ? 0 : 1;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { status = "interrupted" }));
            return 130;
        }
        catch (ArgumentException exception)
        {
            return InvalidArguments(exception);
        }
        catch (Exception exception) when (VerificationSmoke.IsOperationalError(exception))
        {
            Console.Error.WriteLine(exception.Message);
            Console.WriteLine(JsonSerializer.Serialize(new { status = "failed", error = exception.Message }));
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= interrupt;
        }
    }

    private static int InvalidArguments(ArgumentException exception)
    {
        Console.Error.WriteLine(exception.Message);
        Console.WriteLine(JsonSerializer.Serialize(new { status = "invalid-arguments", error = exception.Message }));
        return 2;
    }
}

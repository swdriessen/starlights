using System.Diagnostics;

namespace Starlights.Integration.Harness.Tests.Browser;

internal static class OwnedNodeProcess
{
    public static async Task<string> RunAsync(
        string workingDirectory,
        string[] arguments,
        IReadOnlyDictionary<string, string> environment,
        CancellationToken cancellationToken,
        TimeSpan timeout)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo("node")
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var variable in environment)
        {
            start.Environment[variable.Key] = variable.Value;
        }

        using var process = new Process { StartInfo = start };
        if (!process.Start())
        {
            throw new InvalidOperationException("Could not start the owned Node process.");
        }

        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(deadline.Token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            await process.WaitForExitAsync();
            var diagnostics = Redact(await output + await error, environment);
            if (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException("Owned Node process cancelled. " + diagnostics, cancellationToken);
            }

            throw new TimeoutException("Owned Node process exceeded its deadline. " + diagnostics);
        }

        var text = Redact(await output + await error, environment);
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"Owned Node process exited with code {process.ExitCode}.{Environment.NewLine}{text}");
        }

        return text;
    }

    private static string Redact(string text, IReadOnlyDictionary<string, string> environment)
    {
        foreach (var (key, value) in environment)
        {
            if ((key.EndsWith("_PASSWORD", StringComparison.Ordinal)
                || key.EndsWith("_USERNAME", StringComparison.Ordinal)) && value.Length > 0)
            {
                text = text.Replace(value, "[redacted]", StringComparison.Ordinal);
            }
        }

        return text;
    }
}

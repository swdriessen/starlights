using System.Diagnostics;
using System.Text;

namespace Starlights.Cli.Scan;

internal static class ProcessRunner
{
    /// <summary>Starts npm through cmd.exe on Windows, where npm is a .cmd shim that Process cannot resolve by bare name.</summary>
    internal static ProcessRequest Tool(string name, IReadOnlyList<string> arguments, string workingDirectory)
    {
        return OperatingSystem.IsWindows() && name is "npm"
            ? new ProcessRequest("cmd.exe", ["/d", "/c", name, .. arguments], workingDirectory)
            : new ProcessRequest(name, arguments, workingDirectory);
    }

    internal static async Task<ProcessOutput> RunAsync(ProcessRequest request, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(request.FileName)
        {
            WorkingDirectory = request.WorkingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var argument in request.Arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        process.OutputDataReceived += (_, line) => Append(stdout, line.Data, request.EchoToStandardError);
        process.ErrorDataReceived += (_, line) => Append(stderr, line.Data, request.EchoToStandardError);
        var stopwatch = Stopwatch.StartNew();
        if (!process.Start())
        {
            throw new InvalidOperationException($"Could not start {request.FileName}.");
        }
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(request.Timeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            throw new TimeoutException($"{request.FileName} timed out after {request.Timeout.TotalMinutes:0} minutes.");
        }
        process.WaitForExit();
        return new ProcessOutput(process.ExitCode, stdout.ToString(), stderr.ToString(), stopwatch.Elapsed.TotalSeconds);
    }

    private static void Append(StringBuilder buffer, string? line, bool echo)
    {
        if (line is null)
        {
            return;
        }
        lock (buffer)
        {
            buffer.AppendLine(line);
        }
        if (echo)
        {
            Console.Error.WriteLine(line);
        }
    }
}

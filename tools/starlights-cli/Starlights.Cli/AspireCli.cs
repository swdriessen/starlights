using System.Diagnostics;
using System.Text.Json;

namespace Starlights.Cli;

internal sealed class AspireCli(string sourcePath)
{
    internal string AppHostPath { get; } = Path.Combine(sourcePath, "src", "aspire", "Starlights.AppHost", "Starlights.AppHost.csproj");

    internal async Task<string> ExecuteAsync(string[] arguments, CancellationToken cancellationToken, int timeoutSeconds = 240)
    {
        var start = new ProcessStartInfo("aspire")
        {
            WorkingDirectory = sourcePath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        start.ArgumentList.Add(arguments[0]);
        start.ArgumentList.Add("--non-interactive");
        foreach (var argument in arguments.Skip(1))
        {
            start.ArgumentList.Add(argument);
        }
        using var process = Process.Start(start);
        if (process is null)
        {
            throw new InvalidOperationException("Could not start the Aspire CLI.");
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
            var output = await stdout;
            await stderr;
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"Aspire {arguments[0]} failed with exit code {process.ExitCode}. Inspect the AppHost logs.");
            }
            return output;
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
            await process.WaitForExitAsync(CancellationToken.None);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            throw new TimeoutException($"Aspire {arguments[0]} timed out after {timeoutSeconds} seconds.");
        }
    }

    internal static JsonElement ParseJson(string output)
    {
        var lines = output.Trim().Split('\n');
        var first = Array.FindIndex(lines, line => line.TrimStart().StartsWith('{') || line.TrimStart().StartsWith('['));
        if (first < 0)
        {
            throw new InvalidOperationException("Aspire did not return JSON.");
        }
        using var document = JsonDocument.Parse(string.Join('\n', lines[first..]));
        return document.RootElement.Clone();
    }

    internal async Task<JsonElement[]> SessionsAsync(CancellationToken cancellationToken)
    {
        var result = ParseJson(await ExecuteAsync(["ps", "--format", "Json"], cancellationToken, 30));
        if (result.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("Aspire returned an invalid session list.");
        }
        return result.EnumerateArray().Where(session =>
            session.TryGetProperty("appHostPath", out var path)
            && path.ValueKind == JsonValueKind.String
            && string.Equals(Path.GetFullPath(path.GetString()!), AppHostPath, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    internal static void RequireOwnership(JsonElement[] sessions, int processId)
    {
        if (sessions.Length != 1 || sessions[0].GetProperty("appHostPid").GetInt32() != processId)
        {
            throw new InvalidOperationException("AppHost ownership changed; refusing to stop a different session.");
        }
    }

    internal async Task StopOwnedAsync(int processId)
    {
        var running = await SessionsAsync(CancellationToken.None);
        if (running.Length == 0)
        {
            return;
        }
        RequireOwnership(running, processId);
        Console.Error.WriteLine("Stopping the owned Aspire session.");
        await ExecuteAsync(["stop", "--apphost", AppHostPath], CancellationToken.None, 120);
        if ((await SessionsAsync(CancellationToken.None)).Length != 0)
        {
            throw new InvalidOperationException("The owned AppHost did not stop.");
        }
    }

    internal static string BuilderUrl(JsonElement description)
    {
        var resources = description.GetProperty("resources").EnumerateArray()
            .Where(resource => resource.GetProperty("displayName").GetString() == "app-character-builder").ToArray();
        if (resources.Length != 1 || resources[0].GetProperty("state").GetString() != "Running")
        {
            throw new InvalidOperationException("Expected exactly one running Character builder.");
        }
        var endpoints = resources[0].GetProperty("urls").EnumerateArray()
            .Where(endpoint => endpoint.GetProperty("name").GetString() == "http").ToArray();
        if (endpoints.Length != 1)
        {
            throw new InvalidOperationException("Expected one builder HTTP endpoint.");
        }
        var url = new Uri(endpoints[0].GetProperty("url").GetString()!, UriKind.Absolute);
        if (url.Scheme is not ("http" or "https") || !url.IsLoopback || url.UserInfo.Length != 0)
        {
            throw new InvalidOperationException("The builder endpoint must be loopback HTTP or HTTPS.");
        }
        return url.AbsoluteUri;
    }

    internal static Uri MailpitUrl(JsonElement description)
    {
        var resources = description.GetProperty("resources").EnumerateArray()
            .Where(resource => resource.GetProperty("displayName").GetString() == "mailpit").ToArray();
        if (resources.Length != 1)
        {
            throw new InvalidOperationException("Expected exactly one Mailpit resource.");
        }
        var endpoints = resources[0].GetProperty("urls").EnumerateArray()
            .Where(endpoint => endpoint.GetProperty("name").GetString() == "http").ToArray();
        if (endpoints.Length != 1)
        {
            throw new InvalidOperationException("Expected one Mailpit HTTP endpoint.");
        }
        return new Uri(endpoints[0].GetProperty("url").GetString()!, UriKind.Absolute);
    }
}

using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using Microsoft.Playwright;

namespace Starlights.Cli;

internal static class VerificationSmoke
{
    internal static string FindSource(string directory)
    {
        for (var current = new DirectoryInfo(directory); current is not null; current = current.Parent)
        {
            if (File.Exists(Path.Combine(current.FullName, "Starlights.slnx"))
                && File.Exists(Path.Combine(current.FullName, "src", "aspire", "Starlights.AppHost", "Starlights.AppHost.csproj")))
            {
                return current.FullName;
            }
        }
        throw new InvalidOperationException("Run dotnet starlights from the Starlights checkout.");
    }

    internal static bool IsOperationalError(Exception exception)
    {
        return exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException
            or JsonException or KeyNotFoundException or FormatException or PlaywrightException
            or Win32Exception or OperationCanceledException or TimeoutException;
    }

    internal static async Task<SmokeResult> RunAsync(SmokeOptions options, CancellationToken cancellationToken, bool createCharacter = false)
    {
        var source = FindSource(Environment.CurrentDirectory);
        var result = new SmokeResult { SourcePath = source, Headed = options.Headed, SlowMo = options.SlowMo };
        var aspire = new AspireCli(source);
        var password = $"Aa1!{Guid.NewGuid()}";
        var lockPath = Path.Combine(source, ".agent-work", "verification-smoke.lock");
        var timestamp = DateTime.UtcNow.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture);
        var directory = Path.Combine(source, "artifacts", "verification", $"{timestamp}-{result.SessionId}");
        FileStream? sessionLock = null;
        IPlaywright? playwright = null;
        IBrowser? browser = null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lockPath)!);
            sessionLock = new FileStream(lockPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await JsonSerializer.SerializeAsync(sessionLock, new { pid = Environment.ProcessId, result.SessionId }, cancellationToken: cancellationToken);
            if ((await aspire.SessionsAsync(cancellationToken)).Length != 0)
            {
                throw new InvalidOperationException("This checkout already has an Aspire session. Stop it yourself before running verification.");
            }
            playwright = await Playwright.CreateAsync();
            browser = await playwright.Chromium.LaunchAsync(new() { Headless = !options.Headed, SlowMo = options.SlowMo });
            Console.Error.WriteLine("Starting an isolated Aspire verification environment.");
            var started = AspireCli.ParseJson(await aspire.ExecuteAsync([
                "start", "--isolated", "--format", "Json", "--apphost", aspire.AppHostPath, "--", "--verification"
            ], cancellationToken));
            var processId = started.GetProperty("appHostPid").GetInt32();
            if (!string.Equals(started.GetProperty("appHostPath").GetString(), aspire.AppHostPath, StringComparison.OrdinalIgnoreCase)
                || processId <= 0)
            {
                throw new InvalidOperationException("Aspire did not identify the started AppHost.");
            }
            result.AppHostPid = processId;
            result.Cleanup = "pending";
            var dashboard = new Uri(started.GetProperty("dashboardUrl").GetString()!, UriKind.Absolute);
            if (dashboard.Scheme != "https" || dashboard.Host != "localhost" || dashboard.UserInfo.Length != 0)
            {
                throw new InvalidOperationException("Expected a localhost HTTPS Aspire dashboard.");
            }
            Console.Error.WriteLine("Waiting for the Character builder.");
            await aspire.ExecuteAsync(["wait", "app-character-builder", "--timeout", "180", "--apphost", aspire.AppHostPath], cancellationToken);
            result.BuilderUrl = AspireCli.BuilderUrl(AspireCli.ParseJson(await aspire.ExecuteAsync([
                "describe", "app-character-builder", "--format", "Json", "--apphost", aspire.AppHostPath
            ], cancellationToken)));
            Console.Error.WriteLine($"Builder: {result.BuilderUrl}");
            var mailpitDescription = AspireCli.ParseJson(await aspire.ExecuteAsync([
                "describe", "--format", "Json", "--apphost", aspire.AppHostPath
            ], cancellationToken));
            var mailpitUrl = AspireCli.MailpitUrl(mailpitDescription);
            await RunBrowserAsync(browser, result.BuilderUrl, password,
                mailpitUrl, options, directory, createCharacter, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            result.Status = "passed";
        }
        catch (Exception exception) when (IsOperationalError(exception))
        {
            result.AddError(exception, password);
        }
        finally
        {
            if (browser is not null)
            {
                try { await browser.CloseAsync(); }
                catch (PlaywrightException exception) { result.AddError(exception, password); }
            }
            playwright?.Dispose();
            if (result.AppHostPid is int processId)
            {
                try
                {
                    await aspire.StopOwnedAsync(processId);
                    result.Cleanup = "stopped";
                }
                catch (Exception exception) when (IsOperationalError(exception))
                {
                    result.Cleanup = "failed";
                    result.AddError(exception, password);
                }
            }
            if (sessionLock is not null)
            {
                try
                {
                    await sessionLock.DisposeAsync();
                    File.Delete(lockPath);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    result.AddError(exception, password);
                }
            }
        }
        Directory.CreateDirectory(directory);
        result.Videos.AddRange(Directory.EnumerateFiles(directory, "*.webm").Order());
        var resultPath = Path.Combine(directory, "result.json");
        await File.WriteAllTextAsync(resultPath, JsonSerializer.Serialize(result, SmokeResult.JsonOptions));
        Console.Error.WriteLine($"Result: {resultPath}");
        return result;
    }

    private static async Task RunBrowserAsync(IBrowser browser, string builderUrl, string password, Uri mailpitUrl,
        SmokeOptions options, string directory, bool createCharacter, CancellationToken cancellationToken)
    {
        var journey = RunJourneyAsync();
        try
        {
            await journey.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            await browser.CloseAsync();
            try { await journey; }
            catch (PlaywrightException) { /* Closing the browser interrupts pending Playwright operations. */ }
            throw;
        }

        async Task RunJourneyAsync()
        {
            var username = await BrowserSmoke.RegisterAccountAsync(browser, builderUrl, mailpitUrl, password,
                VideoPath("01-account.webm"), options.Resolution, cancellationToken);
            if (createCharacter)
            {
                await BrowserSmoke.VerifyLoginAndCreateCharacterAsync(browser, builderUrl, username, password, VideoPath("02-builder.webm"), options.Resolution);
            }
            else
            {
                await BrowserSmoke.VerifyLoginAsync(browser, builderUrl, username, password, VideoPath("02-builder.webm"), options.Resolution);
            }
        }

        string? VideoPath(string fileName)
        {
            return options.Video ? Path.Combine(directory, fileName) : null;
        }
    }
}

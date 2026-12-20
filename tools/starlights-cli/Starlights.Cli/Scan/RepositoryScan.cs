using System.ComponentModel;
using System.Globalization;
using System.Text.Json;

namespace Starlights.Cli.Scan;

internal sealed class RepositoryScan
{
    private readonly ScanOptions _options;
    private readonly ScanReport _report;
    private readonly CancellationToken _cancellationToken;

    private RepositoryScan(ScanOptions options, ScanReport report, CancellationToken cancellationToken)
    {
        _options = options;
        _report = report;
        _cancellationToken = cancellationToken;
    }

    private string Root => _report.SourcePath;

    internal static async Task<ScanReport> RunAsync(ScanOptions options, CancellationToken cancellationToken)
    {
        var root = VerificationSmoke.FindSource(Environment.CurrentDirectory);
        if (options.Baseline == ScanOptions.ReuseBenchmark
            && !File.Exists(Path.Combine(Path.GetFullPath(options.BenchmarkDirectory!, Environment.CurrentDirectory), "run.json")))
        {
            throw new ArgumentException("--benchmark must name a benchmark run directory containing run.json.");
        }
        if (options.Baseline == ScanOptions.RunTests)
        {
            await RequirePowerShellAsync(root, cancellationToken);
        }
        var id = DateTime.UtcNow.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..8];
        var output = options.OutputDirectory is null
            ? Path.Combine(root, "artifacts", "scout", id)
            : Path.GetFullPath(options.OutputDirectory, Environment.CurrentDirectory);
        await RequireIgnoredAsync(root, output, cancellationToken);
        Directory.CreateDirectory(output);

        var report = new ScanReport { Id = id, SourcePath = root, OutputDirectory = output, SinceDays = options.SinceDays, Topic = options.Topic };
        report.Baseline.Mode = options.Baseline;
        await new RepositoryScan(options, report, cancellationToken).ExecuteAsync();
        report.Status = StatusOf(report.Baseline);
        await File.WriteAllTextAsync(Path.Combine(output, "scan.json"), JsonSerializer.Serialize(report, ScanReport.JsonOptions), cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(output, "scan.md"), ScanSummary.Write(report), cancellationToken);
        return report;
    }

    /// <summary>baseline-failed means red build or tests; incomplete means the requested tests produced no result.</summary>
    internal static string StatusOf(ScanBaseline baseline)
    {
        if (baseline.IsGreen)
        {
            return "completed";
        }
        return baseline.Build == ScanBaseline.Failed || baseline.Tests == ScanBaseline.Failed ? "baseline-failed" : "incomplete";
    }

    private async Task ExecuteAsync()
    {
        _report.Commit = (await GitActivity.GitAsync(Root, _cancellationToken, "rev-parse", "HEAD")).Trim();
        _report.Dirty = (await GitActivity.GitAsync(Root, _cancellationToken, "status", "--porcelain")).Trim().Length > 0;
        var files = await GitActivity.TrackedFilesAsync(Root, _cancellationToken);

        await BaselineAsync();
        if (Includes(ScanTopics.Documentation, ScanTopics.AgentWorkflowDocs))
        {
            await StepAsync("markdown-links", () => Task.FromResult(MarkdownLinks.Signals(Root, files)));
        }
        if (Includes(ScanTopics.CodeQuality, ScanTopics.ObsoleteTests, ScanTopics.DeadCode))
        {
            await StepAsync("source-markers", () => Task.FromResult(SourceMarkers.Signals(Root, files)));
        }
        if (Includes(ScanTopics.CodeQuality, ScanTopics.TestCoverageGaps))
        {
            await StepAsync("git-history", async () =>
            {
                var churn = await GitActivity.ChurnAsync(Root, _options.SinceDays, _cancellationToken);
                var tracked = files.ToHashSet(StringComparer.Ordinal);
                return GitActivity.ChurnSignals(churn, tracked, _options.SinceDays)
                    .Concat(GitActivity.TestGapSignals(files, churn, _options.SinceDays));
            });
        }
        if (Includes(ScanTopics.FrontendLint))
        {
            await FrontendLintAsync();
        }
        if (!Includes(ScanTopics.DependencyHygiene))
        {
            return;
        }
        if (!_options.Dependencies)
        {
            _report.Steps.Add(new ScanStep("dependencies", "skipped", "Pass --dependencies to query NuGet and npm."));
            return;
        }
        await StepAsync("nuget-outdated", async () => ExternalReports.NuGetSignals(
            await DotNetListAsync("--outdated"), vulnerable: false));
        await StepAsync("nuget-vulnerable", async () => ExternalReports.NuGetSignals(
            await DotNetListAsync("--vulnerable", "--include-transitive"), vulnerable: true));
        await StepAsync("npm-outdated", async () => ExternalReports.NpmOutdatedSignals(
            await FrontendAsync([0, 1], "npm", "outdated", "--json", "--workspaces", "--include-workspace-root"),
            WorkspacePackageNames()));
    }

    private bool Includes(params string[] topics)
    {
        return _options.Topic is null || topics.Contains(_options.Topic, StringComparer.Ordinal);
    }

    // npm outdated compares local workspace packages with unrelated public packages of the same name.
    private HashSet<string> WorkspacePackageNames()
    {
        var frontend = Path.Combine(Root, "src", "frontend");
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(frontend, "package.json")));
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (!manifest.RootElement.TryGetProperty("workspaces", out var workspaces) || workspaces.ValueKind != JsonValueKind.Array)
        {
            return names;
        }
        foreach (var workspace in workspaces.EnumerateArray().Select(item => item.GetString() ?? ""))
        {
            var path = Path.Combine(frontend, workspace, "package.json");
            if (File.Exists(path))
            {
                using var package = JsonDocument.Parse(File.ReadAllText(path));
                names.Add(package.RootElement.GetProperty("name").GetString() ?? "");
                names.Add(Path.GetFileName(workspace));
            }
        }
        return names;
    }

    // Warnings come from a non-incremental build: an incremental build skips up-to-date compilers and hides their warnings.
    private async Task BaselineAsync()
    {
        if (_options.Baseline == ScanOptions.ReuseBenchmark)
        {
            var directory = Path.GetFullPath(_options.BenchmarkDirectory!, Environment.CurrentDirectory);
            await StepAsync("build-warnings", async () => BuildWarnings.Signals(BuildWarnings.Parse(
                await File.ReadAllTextAsync(Path.Combine(directory, "build.log"), _cancellationToken), Root)),
                "Warnings from the benchmark's incremental build can be incomplete.");
            await StepAsync("tests", async () => ApplyBenchmark(await ReadBenchmarkAsync(directory), directory, ownsBuild: true));
            return;
        }

        Console.Error.WriteLine("Building Starlights.slnx without incremental reuse.");
        var build = await ProcessRunner.RunAsync(new ProcessRequest("dotnet",
            ["build", "Starlights.slnx", "--no-incremental", "--nologo", "-tl:off"], Root)
        { Timeout = TimeSpan.FromMinutes(30) }, _cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(_report.OutputDirectory, "build.log"), build.StandardOutput + build.StandardError, _cancellationToken);
        _report.Baseline.Build = build.ExitCode == 0 ? ScanBaseline.Passed : ScanBaseline.Failed;
        _report.Baseline.BuildSeconds = Math.Round(build.Seconds, 3);
        await StepAsync("build-warnings", () => Task.FromResult(BuildWarnings.Signals(BuildWarnings.Parse(build.StandardOutput, Root))));
        if (build.ExitCode != 0)
        {
            _report.Baseline.Error = "Build failed; see build.log.";
            return;
        }
        if (_options.Baseline == ScanOptions.BuildOnly)
        {
            _report.Steps.Add(new ScanStep("tests", "skipped", "--no-tests"));
            return;
        }
        await StepAsync("tests", RunBenchmarkAsync);
    }

    private async Task<IEnumerable<ScanSignal>> RunBenchmarkAsync()
    {
        var history = Path.Combine(Root, "artifacts", "test-benchmarks");
        var before = Directory.Exists(history) ? Directory.GetDirectories(history).ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
        Console.Error.WriteLine("Running the full .NET suite through tools/diagnostics/benchmark-tests.ps1.");
        await ProcessRunner.RunAsync(new ProcessRequest("pwsh",
            ["-NoProfile", "-File", Path.Combine(Root, "tools", "diagnostics", "benchmark-tests.ps1")], Root)
        { Timeout = TimeSpan.FromMinutes(90), EchoToStandardError = true }, _cancellationToken);
        var created = Directory.Exists(history)
            ? Directory.GetDirectories(history).Where(directory => !before.Contains(directory)
                && File.Exists(Path.Combine(directory, "run.json"))).Order(StringComparer.Ordinal).LastOrDefault()
            : null;
        if (created is null)
        {
            _report.Baseline.Error = "The benchmark script produced no run.json; tests have no result.";
            throw new InvalidOperationException(_report.Baseline.Error);
        }
        return ApplyBenchmark(await ReadBenchmarkAsync(created), created, ownsBuild: false);
    }

    private async Task<BenchmarkResult> ReadBenchmarkAsync(string directory)
    {
        return BenchmarkRun.Read(await File.ReadAllTextAsync(Path.Combine(directory, "run.json"), _cancellationToken));
    }

    private IEnumerable<ScanSignal> ApplyBenchmark(BenchmarkResult run, string directory, bool ownsBuild)
    {
        var baseline = _report.Baseline;
        baseline.BenchmarkDirectory = directory;
        baseline.TestSeconds = run.TestSeconds;
        if (ownsBuild)
        {
            baseline.Build = run.BuildPassed ? ScanBaseline.Passed : ScanBaseline.Failed;
            baseline.BuildSeconds = run.BuildSeconds;
        }
        if (!run.BuildPassed)
        {
            baseline.Tests = ScanBaseline.Failed;
            baseline.Error = run.Error ?? "The benchmark build failed; see its build.log.";
            return [];
        }
        baseline.Tests = run.Passed ? ScanBaseline.Passed : ScanBaseline.Failed;
        baseline.Error = run.Error;
        baseline.PassedTests = run.Tests.Count(test => test.Outcome == "Passed");
        baseline.FailedTestCount = run.Tests.Count(test => test.Outcome == "Failed");
        baseline.SkippedTests = run.Tests.Count(test => test.Outcome == "Skipped");
        baseline.FailedTests.AddRange(run.Tests.Where(test => test.Outcome == "Failed").Select(test => test.FullName));
        return BenchmarkRun.Signals(run).ToArray();
    }

    private async Task FrontendLintAsync()
    {
        if (!Directory.Exists(Path.Combine(Root, "src", "frontend", "node_modules")))
        {
            _report.Steps.Add(new ScanStep("frontend-lint", "skipped", "Run npm ci in src/frontend first."));
            return;
        }
        await StepAsync("frontend-lint", async () => ExternalReports.OxlintSignals(
            await FrontendAsync([0, 1], "node", Path.Combine("node_modules", "oxlint", "bin", "oxlint"), "apps", "packages", "--format", "json")));
    }

    private async Task<string> FrontendAsync(int[] acceptedExitCodes, string command, params string[] arguments)
    {
        var result = await ProcessRunner.RunAsync(ProcessRunner.Tool(command, arguments,
            Path.Combine(Root, "src", "frontend")), _cancellationToken);
        if (!acceptedExitCodes.Contains(result.ExitCode))
        {
            throw new InvalidOperationException($"{command} {arguments[0]} failed with exit code {result.ExitCode}: {result.StandardError.Trim()}");
        }
        return result.StandardOutput;
    }

    // Non-NuGet projects (.esproj) are reported as problems with exit code 1 while PackageReference projects are still listed.
    private async Task<string> DotNetListAsync(params string[] filters)
    {
        var result = await ProcessRunner.RunAsync(new ProcessRequest("dotnet",
            ["list", "Starlights.slnx", "package", .. filters, "--format", "json"], Root), _cancellationToken);
        if (result.ExitCode != 0 && !result.StandardOutput.Contains("\"projects\"", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"dotnet list package {filters[0]} failed: {(result.StandardError + result.StandardOutput).Trim()}");
        }
        return result.StandardOutput;
    }

    private async Task StepAsync(string name, Func<Task<IEnumerable<ScanSignal>>> run, string? note = null)
    {
        Console.Error.WriteLine($"Scanning: {name}");
        try
        {
            var signals = (await run()).Where(signal => _options.Topic is null || signal.Topic == _options.Topic).ToArray();
            _report.Signals.AddRange(signals);
            _report.Steps.Add(new ScanStep(name, "completed", $"{signals.Length} signals." + (note is null ? "" : " " + note)));
        }
        catch (Exception exception) when (VerificationSmoke.IsOperationalError(exception) && !_cancellationToken.IsCancellationRequested)
        {
            _report.Steps.Add(new ScanStep(name, "failed", exception.Message));
        }
    }

    private static async Task RequireIgnoredAsync(string root, string output, CancellationToken cancellationToken)
    {
        var trimmed = Path.TrimEndingDirectorySeparator(output);
        if (string.Equals(trimmed, root, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Scan output cannot be the checkout root; use artifacts\\scout.");
        }
        if (!trimmed.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        var result = await ProcessRunner.RunAsync(new ProcessRequest("git", ["check-ignore", "-q", "--no-index", output], root), cancellationToken);
        if (result.ExitCode != 0)
        {
            throw new ArgumentException("Scan output inside the checkout must be Git-ignored; use artifacts\\scout.");
        }
    }

    private static async Task RequirePowerShellAsync(string root, CancellationToken cancellationToken)
    {
        const string missing = "PowerShell 7.2+ (pwsh) is required to run tests; install it or pass --no-tests.";
        ProcessOutput result;
        try
        {
            result = await ProcessRunner.RunAsync(new ProcessRequest("pwsh",
                ["-NoProfile", "-Command", "$PSVersionTable.PSVersion.ToString()"], root), cancellationToken);
        }
        catch (Win32Exception)
        {
            throw new InvalidOperationException(missing);
        }
        if (result.ExitCode != 0 || !Version.TryParse(result.StandardOutput.Trim().Split('-')[0], out var version)
            || version < new Version(7, 2))
        {
            throw new InvalidOperationException(missing);
        }
    }
}

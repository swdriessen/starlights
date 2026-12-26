using System.CommandLine;
using System.Globalization;
using Starlights.Cli.Scan;

namespace Starlights.Cli;

internal sealed class CliParser
{
    private readonly SmokeCommandOptions _smokeOptions = new();
    private readonly SmokeCommandOptions _smoke2Options = new();
    private readonly Option<bool> _noTests = new("--no-tests") { Description = "Build only; cannot be combined with --benchmark." };
    private readonly Option<string> _benchmark = new("--benchmark") { Description = "Reuse a benchmark run instead of building and testing.", HelpName = "run-directory" };
    private readonly Option<int> _sinceDays = new("--since-days") { Description = "Git history window in days (1-365).", HelpName = "days", DefaultValueFactory = _ => 14 };
    private readonly Option<bool> _dependencies = new("--dependencies") { Description = "Query NuGet for outdated and vulnerable packages and npm for outdated packages (network access)." };
    private readonly Option<string> _output = new("--output") { Description = "Report directory (default: artifacts/scout/<id>); checkout paths must be Git-ignored.", HelpName = "directory" };
    private readonly Argument<string> _snapshotRepository = new("repository") { Arity = ArgumentArity.ZeroOrOne, DefaultValueFactory = _ => "." };
    private readonly Argument<string> _snapshotBefore = new("before");
    private readonly Argument<string> _snapshotAfter = new("after");
    private readonly Option<string> _topic = new("--topic")
    {
        Description = $"Scan one topic (default: all). Topics: {string.Join(", ", ScanTopics.All)}. The selected baseline still runs.",
        HelpName = "topic"
    };

    internal CliParser()
    {
        SmokeCommand = _smokeOptions.CreateCommand("smoke", "Verify account registration and sign-in/out/in in an isolated Aspire environment.");
        Smoke2Command = _smoke2Options.CreateCommand("smoke2", "Create and verify a level 3 Human Fighter with the Soldier background.");
        var verify = new Command("verify", "Run verification workflows.") { SmokeCommand, Smoke2Command };
        ScanCommand = new Command("scan", "Collect improvement signals (default: build and test using PowerShell 7.2+).")
        {
            _noTests, _benchmark, _sinceDays, _dependencies, _output, _topic
        };
        SnapshotCaptureCommand = new Command("capture", "Capture a repository snapshot.") { _snapshotRepository };
        SnapshotCompareCommand = new Command("compare", "Compare two repository snapshots.") { _snapshotBefore, _snapshotAfter };
        var snapshot = new Command("snapshot", "Capture and compare repository state.") { SnapshotCaptureCommand, SnapshotCompareCommand };
        Root = new RootCommand("Starlights development tools. Run as dotnet starlights. Results are JSON on stdout; progress and errors on stderr. Exit codes: 0 success, 1 failure, 2 invalid arguments, 130 interrupted.") { verify, ScanCommand, snapshot };
        _sinceDays.Validators.Add(result =>
        {
            if (!result.Implicit && (result.Tokens.Count != 1
                || !int.TryParse(result.Tokens[0].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                || value is < 1 or > 365))
            {
                result.AddError("--since-days requires an integer from 1 to 365.");
            }
        });
        _benchmark.Validators.Add(result =>
        {
            if (result.Tokens.Count != 1 || result.Tokens[0].Value.StartsWith("--", StringComparison.Ordinal))
            {
                result.AddError("--benchmark requires a run directory.");
            }
        });
        _output.Validators.Add(result =>
        {
            if (result.Tokens.Count != 1 || result.Tokens[0].Value.StartsWith("--", StringComparison.Ordinal))
            {
                result.AddError("--output requires a directory.");
            }
        });
        _topic.Validators.Add(result =>
        {
            if (result.Tokens.Count != 1 || !ScanTopics.All.Contains(result.Tokens[0].Value, StringComparer.Ordinal))
            {
                result.AddError($"--topic requires one of: {string.Join(", ", ScanTopics.All)}.");
            }
        });
        ScanCommand.Validators.Add(result =>
        {
            if (result.GetValue(_noTests) && result.GetResult(_benchmark) is not null)
            {
                result.AddError("--no-tests and --benchmark cannot be combined.");
            }
        });
    }

    internal RootCommand Root { get; }
    internal Command SmokeCommand { get; }
    internal Command Smoke2Command { get; }
    internal Command ScanCommand { get; }
    internal Command SnapshotCaptureCommand { get; }
    internal Command SnapshotCompareCommand { get; }

    internal string GetSnapshotRepository(ParseResult result)
    {
        return result.GetValue(_snapshotRepository) ?? ".";
    }

    internal (string Before, string After) GetSnapshotFiles(ParseResult result)
    {
        return (result.GetValue(_snapshotBefore)!, result.GetValue(_snapshotAfter)!);
    }

    internal SmokeOptions GetSmokeOptions(ParseResult result)
    {
        return result.CommandResult.Command == Smoke2Command
            ? _smoke2Options.GetOptions(result)
            : _smokeOptions.GetOptions(result);
    }

    internal ScanOptions GetScanOptions(ParseResult result)
    {
        var benchmark = result.GetValue(_benchmark);
        var baseline = ScanOptions.RunTests;
        if (benchmark is not null)
        {
            baseline = ScanOptions.ReuseBenchmark;
        }
        else if (result.GetValue(_noTests))
        {
            baseline = ScanOptions.BuildOnly;
        }
        return new ScanOptions(baseline, benchmark, result.GetValue(_sinceDays), result.GetValue(_dependencies), result.GetValue(_output), result.GetValue(_topic));
    }

    private sealed class SmokeCommandOptions
    {
        private readonly Option<bool> _headed = new("--headed") { Description = "Show the browser." };
        private readonly Option<int?> _slowMo = new("--slow-mo") { Description = "Action delay in milliseconds (0-5000).", HelpName = "milliseconds" };
        private readonly Option<bool> _noVideo = new("--no-video") { Description = "Disable the default WebM recordings." };
        private readonly Option<int> _resolution = new("--resolution") { Description = "Browser and video resolution: 720 or 1080 (default: 720).", HelpName = "height", DefaultValueFactory = _ => 720 };

        internal SmokeCommandOptions()
        {
            _slowMo.Validators.Add(result =>
            {
                if (result.Tokens.Count != 1
                    || !int.TryParse(result.Tokens[0].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                    || value > 5000)
                {
                    result.AddError("--slow-mo requires an integer from 0 to 5000.");
                }
            });
            _resolution.Validators.Add(result =>
            {
                if (!result.Implicit && (result.Tokens.Count != 1
                    || !int.TryParse(result.Tokens[0].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                    || value is not (720 or 1080)))
                {
                    result.AddError("--resolution requires 720 or 1080.");
                }
            });
        }

        internal Command CreateCommand(string name, string description)
        {
            return new Command(name, description) { _headed, _slowMo, _noVideo, _resolution };
        }

        internal SmokeOptions GetOptions(ParseResult result)
        {
            return new SmokeOptions(
                result.GetValue(_headed),
                result.GetValue(_slowMo) ?? 0,
                !result.GetValue(_noVideo),
                result.GetValue(_resolution));
        }
    }
}

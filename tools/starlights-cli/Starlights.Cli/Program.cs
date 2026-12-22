using System.CommandLine;
using System.Text.Json;
using Starlights.Cli;
using Starlights.Cli.Scan;

var parser = new CliParser();
var parseResult = parser.Root.Parse(args switch
{
    [] => ["--help"],
    ["verify"] => ["verify", "--help"],
    _ => args
});

if (parseResult.Errors.Count > 0)
{
    var error = string.Join(Environment.NewLine, parseResult.Errors.Select(item => item.Message));
    Console.Error.WriteLine(error);
    Console.WriteLine(JsonSerializer.Serialize(new { status = "invalid-arguments", error }));
    return 2;
}

if (parseResult.Action is not null)
{
    return await parseResult.InvokeAsync();
}

if (parseResult.CommandResult.Command == parser.ScanCommand)
{
    return await ScanCommand.RunAsync(parser.GetScanOptions(parseResult));
}

if (parseResult.CommandResult.Command == parser.SnapshotCaptureCommand)
{
    return await RepositorySnapshot.CaptureCommandAsync(parser.GetSnapshotRepository(parseResult));
}

if (parseResult.CommandResult.Command == parser.SnapshotCompareCommand)
{
    var (before, after) = parser.GetSnapshotFiles(parseResult);
    return await RepositorySnapshot.CompareCommandAsync(before, after);
}

if (parseResult.CommandResult.Command != parser.SmokeCommand
    && parseResult.CommandResult.Command != parser.Smoke2Command)
{
    const string error = "A command is required. Use --help for usage.";
    Console.Error.WriteLine(error);
    Console.WriteLine(JsonSerializer.Serialize(new { status = "invalid-arguments", error }));
    return 2;
}

var options = parser.GetSmokeOptions(parseResult);
using var cancellation = new CancellationTokenSource();
ConsoleCancelEventHandler interrupt = (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};
Console.CancelKeyPress += interrupt;
try
{
    var createCharacter = parseResult.CommandResult.Command == parser.Smoke2Command;
    var result = await VerificationSmoke.RunAsync(options, cancellation.Token, createCharacter);
    Console.WriteLine(JsonSerializer.Serialize(result, SmokeResult.JsonOptions));
    if (cancellation.IsCancellationRequested)
    {
        return 130;
    }
    return result.Status == "passed" ? 0 : 1;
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

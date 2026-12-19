using System.Text.Json;
using Starlights.Cli;

if (args.Length == 0 || args is ["--help"] or ["verify", "--help"] or ["verify", "smoke", "--help"])
{
    Console.WriteLine(SmokeOptions.Help);
    return 0;
}

SmokeOptions options;
try
{
    options = SmokeOptions.Parse(args);
}
catch (ArgumentException exception)
{
    Console.Error.WriteLine(exception.Message);
    Console.WriteLine(JsonSerializer.Serialize(new { status = "invalid-arguments", error = exception.Message }));
    return 2;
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
    var result = await VerificationSmoke.RunAsync(options, cancellation.Token);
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

using System.Diagnostics;

namespace Starlights.Cli.Tests;

[TestClass]
public sealed class CommandLineTests
{
    [TestMethod]
    [DataRow("", "verify", "scan")]
    [DataRow("-h", "verify", "scan")]
    [DataRow("--help", "verify", "scan")]
    [DataRow("verify -h", "smoke", "verify")]
    [DataRow("verify --help", "smoke", "verify")]
    [DataRow("verify smoke -h", "--slow-mo", "--video")]
    [DataRow("verify smoke --help", "--slow-mo", "--video")]
    [DataRow("scan -h", "--since-days", "--benchmark")]
    [DataRow("scan --help", "--since-days", "--benchmark")]
    public async Task Help_DisplaysCommandsAndOptionsWithoutStartingWork(string arguments, string first, string second)
    {
        // act
        var (exitCode, output, error) = await RunAsync(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        // assert
        Assert.AreEqual(0, exitCode, error);
        Assert.Contains(first, output);
        Assert.Contains(second, output);
        Assert.AreEqual(string.Empty, error);
    }

    [TestMethod]
    [DataRow("scan --since-days 0")]
    [DataRow("scan --no-tests --benchmark run")]
    [DataRow("verify smoke --slow-mo 5001")]
    [DataRow("verify smoke --slow-mo invalid")]
    [DataRow("verify smoke --unknown")]
    public async Task InvalidArguments_ReturnJsonAndExitTwo(string arguments)
    {
        // act
        var (exitCode, output, error) = await RunAsync(arguments.Split(' '));

        // assert
        Assert.AreEqual(2, exitCode);
        Assert.Contains("\"status\":\"invalid-arguments\"", output);
        Assert.AreNotEqual(string.Empty, error);
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(typeof(SmokeOptions).Assembly.Location);
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Failed to start the CLI.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await output, await error);
    }
}

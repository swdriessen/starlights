using System.Globalization;

namespace Starlights.Cli;

internal sealed record SmokeOptions(bool Headed, int SlowMo, bool Video = false)
{
    internal const string Help = """
        Usage: dotnet starlights verify smoke [--human] [--headed] [--slow-mo <0-5000>] [--video]
        Runs an isolated Aspire environment and verifies demo sign-in/out/in.
        --human: visible browser with a 500 ms action delay.
        --headed: visible browser without changing the delay.
        --slow-mo: override the action delay in milliseconds.
        --video: record the dashboard and builder journeys as WebM files in the session folder.
        Results are JSON on stdout; progress is written to stderr.
        Exit codes: 0 passed, 1 failed, 2 invalid arguments, 130 interrupted.
        """;

    internal static SmokeOptions Parse(string[] args)
    {
        if (args is not ["verify", "smoke", ..])
        {
            throw new ArgumentException("Expected 'verify smoke'. Use --help for usage.");
        }

        var headed = false;
        var human = false;
        var video = false;
        int? slowMo = null;
        for (var index = 2; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--human":
                    human = true;
                    headed = true;
                    break;
                case "--headed":
                    headed = true;
                    break;
                case "--video":
                    video = true;
                    break;
                case "--slow-mo":
                    index++;
                    if (index >= args.Length
                        || !int.TryParse(args[index], NumberStyles.None, CultureInfo.InvariantCulture, out var delay)
                        || delay > 5000)
                    {
                        throw new ArgumentException("--slow-mo requires an integer from 0 to 5000.");
                    }
                    slowMo = delay;
                    break;
                default:
                    throw new ArgumentException($"Unknown option: {args[index]}. Use --help for usage.");
            }
        }
        return new SmokeOptions(headed, slowMo ?? (human ? 500 : 0), video);
    }
}

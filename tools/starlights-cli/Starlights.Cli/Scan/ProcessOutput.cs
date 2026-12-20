namespace Starlights.Cli.Scan;

internal sealed record ProcessOutput(int ExitCode, string StandardOutput, string StandardError, double Seconds);

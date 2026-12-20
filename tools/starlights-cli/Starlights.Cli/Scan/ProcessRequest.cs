namespace Starlights.Cli.Scan;

internal sealed record ProcessRequest(string FileName, IReadOnlyList<string> Arguments, string WorkingDirectory)
{
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(5);
    public bool EchoToStandardError { get; init; }
}

namespace Starlights.Cli.Scan;

internal sealed record BuildWarning(string File, int? Line, string Code, string Message, string Project);

using System.Text.Json;
using System.Text.RegularExpressions;

namespace Starlights.Cli;

internal sealed class SmokeResult
{
    internal static JsonSerializerOptions JsonOptions { get; } = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string SessionId { get; } = Guid.NewGuid().ToString();
    public required string SourcePath { get; init; }
    public string Status { get; set; } = "failed";
    public required bool Headed { get; init; }
    public required int SlowMo { get; init; }
    public int? AppHostPid { get; set; }
    public string? BuilderUrl { get; set; }
    public string Cleanup { get; set; } = "not-started";
    public List<string> Videos { get; } = [];
    public List<string> Errors { get; } = [];

    internal void AddError(Exception exception, string password)
    {
        var message = exception.Message.Replace(password, "[REDACTED]", StringComparison.Ordinal);
        message = Regex.Replace(message, """https://localhost:\d+/login\?t=[^\s"'<>]+""", "[REDACTED DASHBOARD LOGIN]");
        Errors.Add(message);
        Status = "failed";
        Console.Error.WriteLine(message);
    }
}

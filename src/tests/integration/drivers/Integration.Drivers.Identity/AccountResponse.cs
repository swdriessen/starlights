using System.Net;
using System.Text.Json;

namespace Starlights.Integration.Drivers.Identity;

/// <summary>
/// The observable result of an account request, comparable across requests.
/// </summary>
public sealed record AccountResponse(HttpStatusCode Status, string Body)
{
    /// <summary>
    /// Gets the lowercase names of the request fields reported as invalid.
    /// </summary>
    public IReadOnlyList<string> InvalidFields => Property("errors") is { } errors
        ? [.. errors.EnumerateObject().Select(error => error.Name.ToLowerInvariant())]
        : [];

    /// <summary>
    /// Gets the machine-readable problem code, when present.
    /// </summary>
    public string? Code => Property("code")?.GetString();

    private JsonElement? Property(string name)
    {
        if (Body.Length == 0)
        {
            return null;
        }

        using var document = JsonDocument.Parse(Body);
        return document.RootElement.TryGetProperty(name, out var value) ? value.Clone() : null;
    }
}

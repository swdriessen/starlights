using Microsoft.AspNetCore.WebUtilities;

namespace Starlights.Integration.Drivers.Identity;

/// <summary>
/// An account message captured instead of being sent.
/// </summary>
public sealed record ReceivedEmail(string Kind, string Recipient, string Body)
{
    /// <summary>
    /// Gets the emailed link.
    /// </summary>
    public Uri Link => new(Body.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
        .Single(word => word.Contains("://", StringComparison.Ordinal)));

    /// <summary>
    /// Reads a value the browser application would take from the link's fragment.
    /// </summary>
    public string FromLink(string name)
    {
        return QueryHelpers.ParseQuery(Link.Fragment.TrimStart('#'))[name].Single()
            ?? throw new InvalidOperationException($"The emailed link has no '{name}'.");
    }
}

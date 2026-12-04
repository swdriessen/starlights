using System.Runtime.CompilerServices;

namespace Starlights.Integration.Drivers.Identity;

/// <summary>
/// Stores identity credentials and per-browser antiforgery state for one test.
/// </summary>
public sealed class IdentityDriverContext
{
    /// <summary>
    /// Gets the default test account username.
    /// </summary>
    public const string DefaultUsername = "owner";

    /// <summary>
    /// Gets the default test account password.
    /// </summary>
    public const string DefaultPassword = "Character-fixture-only-42!";

    internal Dictionary<string, string> Passwords { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal ConditionalWeakTable<HttpClient, AntiforgeryTokenState> AntiforgeryTokens { get; } = new();
}

using Starlights.Modules.Identity.Features.Session;

namespace Starlights.Modules.Identity.Features;

/// <summary>
/// Provides operations for managing the current identity session.
/// </summary>
internal interface IIdentitySessions
{
    /// <summary>
    /// Signs in to a local account using a nonpersistent browser session.
    /// </summary>
    Task<bool> SignInAsync(string username, string password, CancellationToken cancellationToken);

    /// <summary>
    /// Ends the current browser session.
    /// </summary>
    Task SignOutAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Returns the authenticated account's identity.
    /// </summary>
    SessionResponse GetSession();
}

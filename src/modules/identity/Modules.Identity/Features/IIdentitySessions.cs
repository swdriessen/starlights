using Starlights.Modules.Identity.Features.Session;
using Starlights.Modules.Identity.Features.SignIn;

namespace Starlights.Modules.Identity.Features;

/// <summary>
/// Provides operations for managing the current identity session.
/// </summary>
internal interface IIdentitySessions
{
    /// <summary>
    /// Signs in with a username or email address using a nonpersistent browser session.
    /// </summary>
    Task<SignInOutcome> SignInAsync(string identifier, string password, CancellationToken cancellationToken);

    /// <summary>
    /// Ends the current browser session.
    /// </summary>
    Task SignOutAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Returns the authenticated account's identity.
    /// </summary>
    SessionResponse GetSession();
}

using Starlights.Modules.Identity.Data;
using Starlights.Modules.Identity.Email;

namespace Starlights.Modules.Identity.Accounts;

/// <summary>
/// Composes account messages and queues them without waiting for delivery.
/// </summary>
internal interface IAccountMessenger
{
    /// <summary>
    /// Reserves one message of this kind for an address; false means its limit is reached and nothing may be sent.
    /// </summary>
    bool TryReserve(AccountMessageKind kind, string address);

    void SendConfirmation(ApplicationUser user, string token);

    void SendAlreadyRegistered(string address);

    void SendPasswordReset(ApplicationUser user, string token);

    void SendEmailChange(ApplicationUser user, string newEmail, string token);

    void SendEmailChangeNotice(string address);
}

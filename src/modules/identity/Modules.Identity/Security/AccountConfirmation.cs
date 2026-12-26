using Microsoft.AspNetCore.Identity;
using Starlights.Modules.Identity.Data;

namespace Starlights.Modules.Identity.Security;

/// <summary>
/// Exempts operator-provisioned accounts without an email address from confirmation.
/// </summary>
internal sealed class AccountConfirmation : IUserConfirmation<ApplicationUser>
{
    public Task<bool> IsConfirmedAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
    {
        return Task.FromResult(user.Email is null || user.EmailConfirmed);
    }
}

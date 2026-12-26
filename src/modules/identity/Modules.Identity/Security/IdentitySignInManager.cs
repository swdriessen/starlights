using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Starlights.Modules.Identity.Data;

namespace Starlights.Modules.Identity.Security;

internal sealed class IdentitySignInManager(
    UserManager<ApplicationUser> users,
    IHttpContextAccessor accessor,
    IUserClaimsPrincipalFactory<ApplicationUser> claims,
    IOptions<IdentityOptions> options,
    ILogger<SignInManager<ApplicationUser>> logger,
    IAuthenticationSchemeProvider schemes,
    IUserConfirmation<ApplicationUser> confirmation)
    : SignInManager<ApplicationUser>(users, accessor, claims, options, logger, schemes, confirmation)
{
    public override async Task<bool> CanSignInAsync(ApplicationUser user)
    {
        return !user.IsDisabled && !user.IsPendingRegistration && await base.CanSignInAsync(user);
    }

    /// <summary>
    /// Checks a password with lockout for an account that may not be allowed to sign in, which the framework
    /// otherwise rejects before looking at the password.
    /// </summary>
    public async Task<bool> VerifyPasswordAsync(ApplicationUser user, string password)
    {
        if (await UserManager.IsLockedOutAsync(user))
        {
            SpendPasswordCheck(password);
            return false;
        }
        if (!await UserManager.CheckPasswordAsync(user, password))
        {
            await UserManager.AccessFailedAsync(user);
            return false;
        }

        await UserManager.ResetAccessFailedCountAsync(user);
        return true;
    }

    /// <summary>
    /// Does the work of a password check when there is nothing to check, so response time does not reveal accounts.
    /// </summary>
    public void SpendPasswordCheck(string password)
    {
        UserManager.PasswordHasher.HashPassword(new ApplicationUser(), password);
    }
}

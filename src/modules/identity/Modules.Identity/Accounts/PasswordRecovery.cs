using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Starlights.Modules.Identity.Data;
using Starlights.Modules.Identity.Email;
using Starlights.Modules.Identity.Features;

namespace Starlights.Modules.Identity.Accounts;

internal sealed class PasswordRecovery : IPasswordRecovery
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly IAccountMessenger _messenger;
    private readonly TimeProvider _time;
    private readonly ILogger<PasswordRecovery> _logger;

    /// <summary>
    /// Creates the emailed password recovery workflows.
    /// </summary>
    public PasswordRecovery(UserManager<ApplicationUser> users, IAccountMessenger messenger,
        TimeProvider time, ILogger<PasswordRecovery> logger)
    {
        _users = users;
        _messenger = messenger;
        _time = time;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task RequestAsync(string email, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var activity = IdentitySessions.ActivitySource.StartActivity("RequestPasswordReset");
        var user = await _users.FindByEmailAsync(email);
        if (user is null || user.IsDisabled || user.HasExpired(_time)
            || !_messenger.TryReserve(AccountMessageKind.ResetPassword, email))
        {
            return;
        }

        _messenger.SendPasswordReset(user, await _users.GeneratePasswordResetTokenAsync(user));
    }

    /// <inheritdoc />
    public async Task<AccountErrors> ResetAsync(Guid userId, string token, string newPassword, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var activity = IdentitySessions.ActivitySource.StartActivity("ResetPasswordByEmail");
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user is null || user.IsDisabled || user.HasExpired(_time)
            || !await _users.VerifyUserTokenAsync(user, _users.Options.Tokens.PasswordResetTokenProvider,
                UserManager<ApplicationUser>.ResetPasswordTokenPurpose, token))
        {
            return AccountErrors.InvalidLink;
        }

        // The emailed token proves ownership of the address; both facts are saved together with the new password.
        user.EmailConfirmed = true;
        user.RegistrationExpiresAtUtc = null;
        var reset = await _users.ResetPasswordAsync(user, token, newPassword);
        if (!reset.Succeeded)
        {
            return AccountErrors.For("newPassword", [.. reset.Errors.Select(error => error.Description)]);
        }

        _logger.LogInformation("Account {UserId} reset its password and revoked its sessions", user.Id);
        return AccountErrors.None;
    }
}

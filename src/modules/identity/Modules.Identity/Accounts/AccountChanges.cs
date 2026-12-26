using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Starlights.Modules.Identity.Data;
using Starlights.Modules.Identity.Email;
using Starlights.Modules.Identity.Features;
using Starlights.Modules.Identity.Security;
using Starlights.Platform.Hosting;

namespace Starlights.Modules.Identity.Accounts;

internal sealed class AccountChanges : IAccountChanges
{
    private readonly IdentitySignInManager _signIn;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IdentityContext _context;
    private readonly IPendingRegistrations _pending;
    private readonly IAccountMessenger _messenger;
    private readonly IEmailRecipientPolicy _recipients;
    private readonly ICurrentUser _currentUser;
    private readonly ILogger<AccountChanges> _logger;

    /// <summary>
    /// Creates the signed-in account change workflows.
    /// </summary>
    public AccountChanges(
        IdentitySignInManager signIn,
        IdentityContext context,
        IPendingRegistrations pending,
        IAccountMessenger messenger,
        IEmailRecipientPolicy recipients,
        ICurrentUser currentUser,
        ILogger<AccountChanges> logger)
    {
        _signIn = signIn;
        _users = signIn.UserManager;
        _context = context;
        _pending = pending;
        _messenger = messenger;
        _recipients = recipients;
        _currentUser = currentUser;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<AccountErrors> ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var activity = IdentitySessions.ActivitySource.StartActivity("ChangePassword");
        var user = await GetCurrentAccountAsync();
        if (!await _signIn.VerifyPasswordAsync(user, currentPassword))
        {
            return AccountErrors.For("currentPassword", "The current password is incorrect, or the account is temporarily locked.");
        }

        var change = await _users.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!change.Succeeded)
        {
            return AccountErrors.For("newPassword", [.. change.Errors.Select(error => error.Description)]);
        }

        // The change revoked every session; this one continues with a fresh security stamp.
        await _signIn.RefreshSignInAsync(user);
        _logger.LogInformation("Account {UserId} changed its password and revoked its other sessions", user.Id);
        return AccountErrors.None;
    }

    /// <inheritdoc />
    public async Task<AccountErrors> RequestEmailChangeAsync(string newEmail, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var activity = IdentitySessions.ActivitySource.StartActivity("RequestEmailChange");
        if (!EmailAddress.IsValid(newEmail))
        {
            return AccountErrors.For("newEmail", "Enter a valid email address.");
        }
        if (!_recipients.IsPermitted(newEmail))
        {
            return AccountErrors.For("newEmail", "This email address is not permitted here.");
        }

        var user = await GetCurrentAccountAsync();
        if (!await _signIn.VerifyPasswordAsync(user, password))
        {
            return AccountErrors.For("password", "The password is incorrect, or the account is temporarily locked.");
        }
        if (_users.NormalizeEmail(newEmail) == user.NormalizedEmail)
        {
            return AccountErrors.For("newEmail", "This is already your email address.");
        }

        await SendEmailChangeAsync(user, newEmail);
        return AccountErrors.None;
    }

    /// <inheritdoc />
    public async Task<AccountErrors> ConfirmEmailChangeAsync(Guid userId, string newEmail, string token, CancellationToken cancellationToken)
    {
        using var activity = IdentitySessions.ActivitySource.StartActivity("ConfirmEmailChange");
        try
        {
            return await ApplyEmailChangeAsync(userId, newEmail, token, cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            // The unique index rejects an address that was claimed after the check inside the transaction.
            _context.ChangeTracker.Clear();
            if (await _users.FindByEmailAsync(newEmail) is null)
            {
                throw IdentityContext.WithoutStoredValues(exception);
            }

            return AccountErrors.InvalidLink;
        }
    }

    private Task<AccountErrors> ApplyEmailChangeAsync(Guid userId, string newEmail, string token, CancellationToken cancellationToken)
    {
        return _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            var user = await _users.FindByIdAsync(userId.ToString());
            if (user is null || user.IsDisabled || user.IsPendingRegistration
                || !await _users.VerifyUserTokenAsync(user, _users.Options.Tokens.ChangeEmailTokenProvider,
                    UserManager<ApplicationUser>.GetChangeEmailTokenPurpose(newEmail), token))
            {
                return AccountErrors.InvalidLink;
            }

            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
            await _pending.DisplaceAsync(_users.NormalizeEmail(newEmail), cancellationToken);
            if (await _users.FindByEmailAsync(newEmail) is not null)
            {
                return AccountErrors.InvalidLink;
            }

            var change = await _users.ChangeEmailAsync(user, newEmail, token);
            if (!change.Succeeded)
            {
                return AccountErrors.InvalidLink;
            }

            await transaction.CommitAsync(cancellationToken);
            _logger.LogInformation("Account {UserId} changed its email address and revoked its sessions", user.Id);
            return AccountErrors.None;
        });
    }

    private async Task SendEmailChangeAsync(ApplicationUser user, string newEmail)
    {
        if (user.Email is not null && _messenger.TryReserve(AccountMessageKind.EmailChangeRequested, user.Email))
        {
            _messenger.SendEmailChangeNotice(user.Email);
        }

        var holder = await _users.FindByEmailAsync(newEmail);
        if (holder is { IsPendingRegistration: false, Email: { } registeredAddress })
        {
            if (_messenger.TryReserve(AccountMessageKind.AddressAlreadyRegistered, registeredAddress))
            {
                _messenger.SendAlreadyRegistered(registeredAddress);
            }
            return;
        }

        if (_messenger.TryReserve(AccountMessageKind.ConfirmEmailChange, newEmail))
        {
            _messenger.SendEmailChange(user, newEmail, await _users.GenerateChangeEmailTokenAsync(user, newEmail));
        }
    }

    private async Task<ApplicationUser> GetCurrentAccountAsync()
    {
        var userId = _currentUser.UserId ?? throw new InvalidOperationException("An authenticated user is required.");
        return await _users.FindByIdAsync(userId.ToString())
            ?? throw new InvalidOperationException("The authenticated account does not exist.");
    }
}

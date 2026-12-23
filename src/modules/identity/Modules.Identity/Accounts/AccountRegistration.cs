using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Starlights.Modules.Identity.Data;
using Starlights.Modules.Identity.Email;
using Starlights.Modules.Identity.Features;
using Starlights.Modules.Identity.Security;

namespace Starlights.Modules.Identity.Accounts;

internal sealed class AccountRegistration : IAccountRegistration
{
    private const int _maxAttempts = 3;

    private readonly IdentitySignInManager _signIn;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IdentityContext _context;
    private readonly IPendingRegistrations _pending;
    private readonly IAccountMessenger _messenger;
    private readonly IEmailRecipientPolicy _recipients;
    private readonly IOptions<RegistrationOptions> _registration;
    private readonly AccountLinkOptions _links;
    private readonly TimeProvider _time;
    private readonly ILogger<AccountRegistration> _logger;

    /// <summary>
    /// Creates the self-service registration workflows.
    /// </summary>
    public AccountRegistration(
        IdentitySignInManager signIn,
        IdentityContext context,
        IPendingRegistrations pending,
        IAccountMessenger messenger,
        IEmailRecipientPolicy recipients,
        IOptions<RegistrationOptions> registration,
        IOptions<AccountLinkOptions> links,
        TimeProvider time,
        ILogger<AccountRegistration> logger)
    {
        _signIn = signIn;
        _users = signIn.UserManager;
        _context = context;
        _pending = pending;
        _messenger = messenger;
        _recipients = recipients;
        _registration = registration;
        _links = links.Value;
        _time = time;
        _logger = logger;
    }

    /// <inheritdoc />
    public bool IsEnabled => _registration.Value.Enabled;

    /// <inheritdoc />
    public async Task<AccountErrors> RegisterAsync(string username, string email, string password, CancellationToken cancellationToken)
    {
        using var activity = IdentitySessions.ActivitySource.StartActivity("RegisterAccount");
        var errors = await ValidateAsync(username, email, password);
        if (errors.HasErrors)
        {
            return errors;
        }

        await _pending.ReleaseExpiredAsync(cancellationToken);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await RegisterOnceAsync(username, email, password);
            }
            catch (DbUpdateException) when (attempt < _maxAttempts)
            {
                // A concurrent registration claimed the username or address; decide again from the stored state.
                _context.ChangeTracker.Clear();
            }
        }
    }

    /// <inheritdoc />
    public async Task<AccountErrors> ConfirmAsync(Guid userId, string token, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var activity = IdentitySessions.ActivitySource.StartActivity("ConfirmEmail");
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user is null || user.IsDisabled || user.HasExpired(_time)
            || !await _users.VerifyUserTokenAsync(user, _users.Options.Tokens.EmailConfirmationTokenProvider,
                UserManager<ApplicationUser>.ConfirmEmailTokenPurpose, token))
        {
            return AccountErrors.InvalidLink;
        }

        // The token holder can reset the password anyway, so guesses here need no lockout beyond the request limit.
        if (!await _users.CheckPasswordAsync(user, password))
        {
            return AccountErrors.For("password", "Enter the password chosen during registration, or reset it.");
        }

        user.RegistrationExpiresAtUtc = null;
        var confirmation = await _users.ConfirmEmailAsync(user, token);
        if (!confirmation.Succeeded)
        {
            return AccountErrors.InvalidLink;
        }

        _logger.LogInformation("Account {UserId} confirmed its email address", user.Id);
        return AccountErrors.None;
    }

    /// <inheritdoc />
    public async Task ResendConfirmationAsync(string email, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var activity = IdentitySessions.ActivitySource.StartActivity("ResendConfirmation");
        var user = await _users.FindByEmailAsync(email);
        if (user is null || user.IsDisabled || user.EmailConfirmed || user.HasExpired(_time)
            || !_messenger.TryReserve(AccountMessageKind.ConfirmRegistration, email))
        {
            return;
        }

        if (user.IsPendingRegistration)
        {
            user.RegistrationExpiresAtUtc = NextExpiry();
            var extension = await _users.UpdateAsync(user);
            if (!extension.Succeeded)
            {
                return;
            }
        }

        await SendConfirmationAsync(user);
    }

    private async Task<AccountErrors> ValidateAsync(string username, string email, string password)
    {
        var fields = new Dictionary<string, string[]>();
        var allowedCharacters = _users.Options.User.AllowedUserNameCharacters;
        var hasValidUsername = !username.Contains('@')
            && (string.IsNullOrEmpty(allowedCharacters) || username.All(allowedCharacters.Contains));
        if (!hasValidUsername)
        {
            fields["username"] = ["Use only letters, digits and these characters: - . _ +"];
        }
        if (!EmailAddress.IsValid(email))
        {
            fields["email"] = ["Enter a valid email address."];
        }
        else if (!_recipients.IsPermitted(email))
        {
            fields["email"] = ["This email address is not permitted here."];
        }

        List<string> passwordErrors = [];
        foreach (var validator in _users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(_users, new ApplicationUser { UserName = username, Email = email }, password);
            passwordErrors.AddRange(result.Errors.Select(error => error.Description));
        }
        if (passwordErrors.Count > 0)
        {
            fields["password"] = [.. passwordErrors];
        }

        return new AccountErrors(fields);
    }

    private async Task<AccountErrors> RegisterOnceAsync(string username, string email, string password)
    {
        var usernameHolder = await _users.FindByNameAsync(username);
        var addressHolder = await _users.FindByEmailAsync(email);
        var replaceable = addressHolder is { IsPendingRegistration: true } ? addressHolder : null;
        if (usernameHolder is not null && usernameHolder.Id != replaceable?.Id)
        {
            return AccountErrors.For("username", _users.ErrorDescriber.DuplicateUserName(username).Description);
        }

        if (addressHolder is null)
        {
            await CreateAsync(username, email, password);
        }
        else if (replaceable is not null)
        {
            await ReplaceAsync(replaceable, username, password);
        }
        else
        {
            NotifyOwner(addressHolder, password);
        }

        return AccountErrors.None;
    }

    private async Task CreateAsync(string username, string email, string password)
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = username,
            Email = email,
            RegistrationExpiresAtUtc = _users.Options.SignIn.RequireConfirmedAccount ? NextExpiry() : null
        };
        EnsureSaved(await _users.CreateAsync(user, password));
        _logger.LogInformation("Registered account {UserId}", user.Id);
        if (_messenger.TryReserve(AccountMessageKind.ConfirmRegistration, email))
        {
            await SendConfirmationAsync(user);
        }
    }

    private async Task ReplaceAsync(ApplicationUser pending, string username, string password)
    {
        if (!_messenger.TryReserve(AccountMessageKind.ConfirmRegistration, AddressOf(pending)))
        {
            // Without a new link, replacing would strand the owner of the link already sent.
            _signIn.SpendPasswordCheck(password);
            return;
        }

        pending.UserName = username;
        pending.PasswordHash = _users.PasswordHasher.HashPassword(pending, password);
        pending.SecurityStamp = Guid.NewGuid().ToString();
        pending.RegistrationExpiresAtUtc = NextExpiry();
        EnsureSaved(await _users.UpdateAsync(pending));
        _logger.LogInformation("Replaced pending registration {UserId}", pending.Id);
        await SendConfirmationAsync(pending);
    }

    private void NotifyOwner(ApplicationUser owner, string password)
    {
        _signIn.SpendPasswordCheck(password);
        var address = AddressOf(owner);
        if (_messenger.TryReserve(AccountMessageKind.AddressAlreadyRegistered, address))
        {
            _messenger.SendAlreadyRegistered(address);
        }
    }

    private async Task SendConfirmationAsync(ApplicationUser user)
    {
        _messenger.SendConfirmation(user, await _users.GenerateEmailConfirmationTokenAsync(user));
    }

    private DateTime NextExpiry()
    {
        return _time.GetUtcNow().UtcDateTime + _links.ConfirmationLifetime;
    }

    private static string AddressOf(ApplicationUser user)
    {
        return user.Email ?? throw new InvalidOperationException("The account has no email address.");
    }

    private static void EnsureSaved(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new DbUpdateConcurrencyException("The registration changed concurrently: "
                + string.Join(", ", result.Errors.Select(error => error.Code)));
        }
    }
}

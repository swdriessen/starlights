using System.Threading.RateLimiting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Starlights.Modules.Identity.Data;
using Starlights.Modules.Identity.Email;

namespace Starlights.Modules.Identity.Accounts;

internal sealed class AccountMessenger : IAccountMessenger, IDisposable
{
    private readonly IEmailQueue _queue;
    private readonly AccountLinkOptions _links;
    private readonly ILogger<AccountMessenger> _logger;
    private readonly PartitionedRateLimiter<(AccountMessageKind Kind, string Address)> _limiter;

    /// <summary>
    /// Creates the messenger with its per-address limits.
    /// </summary>
    public AccountMessenger(IEmailQueue queue, IOptions<AccountLinkOptions> links,
        IOptions<AccountLimitOptions> limits, ILogger<AccountMessenger> logger)
    {
        _queue = queue;
        _links = links.Value;
        _logger = logger;
        _limiter = PartitionedRateLimiter.Create<(AccountMessageKind Kind, string Address), (AccountMessageKind, string)>(
            message => RateLimitPartition.GetFixedWindowLimiter(
                (message.Kind, message.Address.ToUpperInvariant()),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = limits.Value.MessagesPerAddress,
                    Window = limits.Value.MessageWindow
                }));
    }

    /// <inheritdoc />
    public bool TryReserve(AccountMessageKind kind, string address)
    {
        using var lease = _limiter.AttemptAcquire((kind, address));
        if (!lease.IsAcquired)
        {
            _logger.LogWarning("Suppressed a {MessageKind} account message because its address reached the limit", kind);
        }

        return lease.IsAcquired;
    }

    /// <inheritdoc />
    public void SendConfirmation(ApplicationUser user, string token)
    {
        SendLink(AccountMessageKind.ConfirmRegistration, AddressOf(user), "Confirm your Starlights account",
            $"""
            A Starlights account was registered with the username {user.UserName}.

            To confirm your email address, open this link and enter the password you chose:
            {Link("confirm-email", user.Id, token)}

            The link expires in {Describe(_links.ConfirmationLifetime)}. If you did not register, ignore this message.
            """);
    }

    /// <inheritdoc />
    public void SendAlreadyRegistered(string address)
    {
        _queue.Enqueue(new AccountMessage(AccountMessageKind.AddressAlreadyRegistered, address, "Your Starlights account",
            """
            Someone tried to use this email address for a Starlights account, but it already belongs to one.

            If this was you, sign in or reset your password. Otherwise, you can ignore this message; nothing has changed.
            """));
    }

    /// <inheritdoc />
    public void SendPasswordReset(ApplicationUser user, string token)
    {
        SendLink(AccountMessageKind.ResetPassword, AddressOf(user), "Reset your Starlights password",
            $"""
            A password reset was requested for the Starlights account {user.UserName}.

            To choose a new password, open this link:
            {Link("reset-password", user.Id, token)}

            The link expires in {Describe(_links.PasswordResetLifetime)}. If you did not request this, ignore this message.
            """);
    }

    /// <inheritdoc />
    public void SendEmailChange(ApplicationUser user, string newEmail, string token)
    {
        SendLink(AccountMessageKind.ConfirmEmailChange, newEmail, "Confirm your new Starlights email address",
            $"""
            The Starlights account {user.UserName} asked to use this email address.

            To confirm the change, open this link:
            {Link("confirm-email-change", user.Id, token)}&email={Uri.EscapeDataString(newEmail)}

            The link expires in {Describe(_links.ConfirmationLifetime)}. If you did not request this, ignore this message.
            """);
    }

    /// <inheritdoc />
    public void SendEmailChangeNotice(string address)
    {
        _queue.Enqueue(new AccountMessage(AccountMessageKind.EmailChangeRequested, address, "Your Starlights email address",
            """
            A change of email address was requested for your Starlights account. This address stays active until the new one is confirmed.

            If this was not you, change your password now.
            """));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _limiter.Dispose();
    }

    private void SendLink(AccountMessageKind kind, string recipient, string subject, string body)
    {
        if (string.IsNullOrWhiteSpace(_links.PublicBaseUrl))
        {
            _logger.LogWarning("Discarded a {MessageKind} account message because Identity:Links:PublicBaseUrl is not configured", kind);
            return;
        }

        _queue.Enqueue(new AccountMessage(kind, recipient, subject, body));
    }

    private string Link(string page, Guid userId, string token)
    {
        return $"{_links.PublicBaseUrl?.TrimEnd('/')}/{page}#userId={userId}&token={AccountToken.Encode(token)}";
    }

    private static string AddressOf(ApplicationUser user)
    {
        return user.Email ?? throw new InvalidOperationException("The account has no email address.");
    }

    private static string Describe(TimeSpan lifetime)
    {
        var (amount, unit) = lifetime.TotalHours >= 1 ? (lifetime.TotalHours, "hour") : (Math.Max(1, lifetime.TotalMinutes), "minute");
        var rounded = (int)Math.Floor(amount);
        return $"{rounded} {unit}{(rounded == 1 ? string.Empty : "s")}";
    }
}

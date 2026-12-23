namespace Starlights.Modules.Identity.Accounts;

internal sealed class AccountLinkOptions
{
    internal const string SectionName = "Identity:Links";

    /// <summary>
    /// Gets or sets the browser application's address used in emailed links; the request's host is never used.
    /// </summary>
    public string? PublicBaseUrl { get; set; }

    public TimeSpan ConfirmationLifetime { get; set; } = TimeSpan.FromHours(24);

    public TimeSpan PasswordResetLifetime { get; set; } = TimeSpan.FromHours(1);
}

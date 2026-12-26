namespace Starlights.Modules.Identity.Email;

internal sealed class EmailOptions
{
    internal const string SectionName = "Email";

    public EmailDeliveryMode Delivery { get; set; }

    public string From { get; set; } = "Starlights <no-reply@starlights.localhost>";

    public SmtpOptions Smtp { get; set; } = new();

    /// <summary>
    /// Gets or sets the exact addresses ("you@example.com") or whole domains ("*@example.com") that real SMTP may reach.
    /// </summary>
    public string[] AllowedRecipients { get; set; } = [];

    public bool AllowAnyRecipient { get; set; }

    public string? MailpitConnectionString { get; set; }
}

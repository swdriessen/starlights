using Microsoft.Extensions.Options;
using MimeKit;
using Starlights.Modules.Identity.Accounts;

namespace Starlights.Modules.Identity.Email;

internal sealed class EmailOptionsValidator(IOptions<AccountLinkOptions> links) : IValidateOptions<EmailOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailOptions options)
    {
        if (options.Delivery == EmailDeliveryMode.None)
        {
            return ValidateOptionsResult.Success;
        }

        List<string> failures = [];
        if (!MailboxAddress.TryParse(options.From, out _))
        {
            failures.Add("Email:From must be a valid sender address.");
        }
        if (string.IsNullOrWhiteSpace(links.Value.PublicBaseUrl))
        {
            failures.Add("Identity:Links:PublicBaseUrl is required when email delivery is enabled.");
        }

        var server = EmailServer.Resolve(options);
        if (server is null)
        {
            failures.Add(options.Delivery == EmailDeliveryMode.Mailpit
                ? "Mailpit delivery requires the 'mailpit' connection string."
                : "SMTP delivery requires Email:Smtp:Host.");
        }
        else if (options.Delivery == EmailDeliveryMode.Mailpit && !server.IsLocal)
        {
            failures.Add("Mailpit delivery requires a server on the local machine.");
        }

        if (options.Delivery == EmailDeliveryMode.Smtp)
        {
            failures.AddRange(options.AllowedRecipients
                .Where(entry => !IsRecipientEntry(entry))
                .Select(_ => "Email:AllowedRecipients entries must be an address or '*@domain'."));
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsRecipientEntry(string entry)
    {
        var candidate = entry.Trim();
        return EmailAddress.IsValid(candidate.StartsWith("*@", StringComparison.Ordinal) ? "any" + candidate[1..] : candidate);
    }
}

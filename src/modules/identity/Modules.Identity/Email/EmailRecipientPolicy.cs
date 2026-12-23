using Microsoft.Extensions.Options;

namespace Starlights.Modules.Identity.Email;

/// <summary>
/// Restricts real delivery to configured recipients; local modes accept any address because nothing leaves the machine.
/// </summary>
internal sealed class EmailRecipientPolicy(IOptions<EmailOptions> options) : IEmailRecipientPolicy
{
    private const string _domainPrefix = "*@";

    public bool IsPermitted(string address)
    {
        var settings = options.Value;
        if (settings.Delivery != EmailDeliveryMode.Smtp || settings.AllowAnyRecipient)
        {
            return true;
        }

        return settings.AllowedRecipients.Any(entry => Matches(entry.Trim(), address));
    }

    private static bool Matches(string entry, string address)
    {
        return entry.StartsWith(_domainPrefix, StringComparison.Ordinal)
            ? string.Equals(entry[_domainPrefix.Length..], EmailAddress.DomainOf(address), StringComparison.OrdinalIgnoreCase)
            : string.Equals(entry, address, StringComparison.OrdinalIgnoreCase);
    }
}

using System.ComponentModel.DataAnnotations;
using MimeKit;

namespace Starlights.Modules.Identity.Email;

internal static class EmailAddress
{
    internal const int MaxLength = 256;

    private static readonly EmailAddressAttribute _format = new();

    /// <summary>
    /// Accepts only one plain address, so that no display name, list or comment can redirect a message.
    /// </summary>
    public static bool IsValid(string? value)
    {
        return !string.IsNullOrWhiteSpace(value)
            && value.Length <= MaxLength
            && !value.Any(character => char.IsWhiteSpace(character) || char.IsControl(character) || "<>()[],;:\\\"".Contains(character))
            && _format.IsValid(value)
            && MailboxAddress.TryParse(value, out var mailbox)
            && string.Equals(mailbox.Address, value, StringComparison.Ordinal);
    }

    public static string DomainOf(string address)
    {
        return address[(address.LastIndexOf('@') + 1)..];
    }
}

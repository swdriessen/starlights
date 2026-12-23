using System.Data.Common;
using System.Net;
using MailKit.Security;

namespace Starlights.Modules.Identity.Email;

internal sealed record EmailServer(string Host, int Port, SecureSocketOptions Security)
{
    public bool IsLocal => string.Equals(Host, "localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(Host, out var address) && IPAddress.IsLoopback(address));

    public static EmailServer? Resolve(EmailOptions options)
    {
        return options.Delivery switch
        {
            EmailDeliveryMode.Mailpit => ParseMailpit(options.MailpitConnectionString),
            EmailDeliveryMode.Smtp when !string.IsNullOrWhiteSpace(options.Smtp.Host) => new EmailServer(
                options.Smtp.Host, options.Smtp.Port,
                options.Smtp.UseImplicitTls ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls),
            _ => null
        };
    }

    private static EmailServer? ParseMailpit(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return null;
        }

        try
        {
            var builder = new DbConnectionStringBuilder { ConnectionString = connectionString };
            return builder.TryGetValue("endpoint", out var endpoint)
                && Uri.TryCreate(endpoint.ToString(), UriKind.Absolute, out var uri) && uri.Port > 0
                    ? new EmailServer(uri.Host.Trim('[', ']'), uri.Port, SecureSocketOptions.None)
                    : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}

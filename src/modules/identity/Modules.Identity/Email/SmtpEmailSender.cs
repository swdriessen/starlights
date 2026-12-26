using MailKit;
using MailKit.Net.Smtp;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Starlights.Modules.Identity.Email;

internal sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IAccountEmailSender
{
    private const int _timeoutMilliseconds = 30_000;

    public async Task SendAsync(AccountMessage message, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var server = EmailServer.Resolve(settings);
        if (server is null)
        {
            throw new InvalidOperationException("No email server is configured.");
        }

        using var email = CreateEmail(message, settings.From);
        using var client = new SmtpClient { Timeout = _timeoutMilliseconds };
        await client.ConnectAsync(server.Host, server.Port, server.Security, cancellationToken);
        if (settings.Delivery == EmailDeliveryMode.Smtp && !string.IsNullOrEmpty(settings.Smtp.Username))
        {
            await client.AuthenticateAsync(settings.Smtp.Username, settings.Smtp.Password ?? string.Empty, cancellationToken);
        }
        await client.SendAsync(new SendRequest(email), cancellationToken);
        await client.DisconnectAsync(quit: true, cancellationToken);
    }

    private static MimeMessage CreateEmail(AccountMessage message, string from)
    {
        var email = new MimeMessage();
        email.From.Add(MailboxAddress.Parse(from));
        email.To.Add(MailboxAddress.Parse(message.Recipient));
        email.Subject = message.Subject;
        email.Body = new TextPart("plain") { Text = message.Body };
        return email;
    }
}

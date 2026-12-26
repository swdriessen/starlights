using Microsoft.Extensions.Logging;

namespace Starlights.Modules.Identity.Email;

internal sealed class DiscardingEmailSender(ILogger<DiscardingEmailSender> logger) : IAccountEmailSender
{
    public Task SendAsync(AccountMessage message, CancellationToken cancellationToken)
    {
        logger.LogWarning("Discarded a {MessageKind} account message because no email delivery is configured", message.Kind);
        return Task.CompletedTask;
    }
}

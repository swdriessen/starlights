using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace Starlights.Modules.Identity.Email;

internal sealed class EmailQueue(ILogger<EmailQueue> logger) : IEmailQueue
{
    private const int _capacity = 1000;

    private readonly Channel<AccountMessage> _messages = Channel.CreateBounded<AccountMessage>(
        new BoundedChannelOptions(_capacity) { SingleReader = true });

    public void Enqueue(AccountMessage message)
    {
        if (!_messages.Writer.TryWrite(message))
        {
            logger.LogError("Dropped a {MessageKind} account message because the email queue is full", message.Kind);
        }
    }

    public IAsyncEnumerable<AccountMessage> ReadAllAsync(CancellationToken cancellationToken)
    {
        return _messages.Reader.ReadAllAsync(cancellationToken);
    }
}

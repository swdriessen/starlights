namespace Starlights.Modules.Identity.Email;

internal interface IEmailQueue
{
    /// <summary>
    /// Accepts a message for background delivery without waiting; a full queue drops it.
    /// </summary>
    void Enqueue(AccountMessage message);

    IAsyncEnumerable<AccountMessage> ReadAllAsync(CancellationToken cancellationToken);
}

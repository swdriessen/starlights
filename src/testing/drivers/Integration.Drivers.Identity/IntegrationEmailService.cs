using System.Collections.Concurrent;
using Starlights.Modules.Identity.Email;

namespace Starlights.Integration.Drivers.Identity;

/// <summary>
/// Captures account messages at the delivery boundary; nothing leaves the test process.
/// </summary>
public sealed class IntegrationEmailService : IAccountEmailSender
{
    /// <summary>
    /// The domain of synthetic markers used to detect that delivery has caught up; allow it when restricting recipients.
    /// </summary>
    public const string MarkerDomain = "inbox-marker.test";

    private readonly ConcurrentQueue<ReceivedEmail> _emails = new();
    private readonly ConcurrentDictionary<string, TaskCompletionSource> _markers = new();

    internal async Task<IReadOnlyList<ReceivedEmail>> ReadAsync(IEmailQueue queue, CancellationToken cancellationToken)
    {
        // Delivery is ordered, so receiving this marker proves every earlier message was handled.
        var marker = $"{Guid.NewGuid():N}@{MarkerDomain}";
        var received = _markers.GetOrAdd(marker, _ => new(TaskCreationOptions.RunContinuationsAsynchronously));
        queue.Enqueue(new AccountMessage(AccountMessageKind.ConfirmRegistration, marker, "marker", "marker"));
        await received.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        return [.. _emails];
    }

    Task IAccountEmailSender.SendAsync(AccountMessage message, CancellationToken cancellationToken)
    {
        if (_markers.TryRemove(message.Recipient, out var marker))
        {
            marker.SetResult();
        }
        else
        {
            _emails.Enqueue(new ReceivedEmail(message.Kind.ToString(), message.Recipient, message.Body));
        }

        return Task.CompletedTask;
    }
}

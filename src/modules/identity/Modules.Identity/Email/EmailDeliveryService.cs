using System.Diagnostics.Metrics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Starlights.Modules.Identity.Email;

/// <summary>
/// Delivers queued account messages once, checking every recipient again before anything leaves the application.
/// </summary>
internal sealed class EmailDeliveryService : BackgroundService
{
    internal const string MeterName = "Starlights.Modules.Identity";

    private static readonly Meter _meter = new(MeterName);
    private static readonly Counter<long> _deliveries = _meter.CreateCounter<long>("identity.email.deliveries");

    private readonly IEmailQueue _queue;
    private readonly IAccountEmailSender _sender;
    private readonly IEmailRecipientPolicy _recipients;
    private readonly ILogger<EmailDeliveryService> _logger;

    /// <summary>
    /// Creates the background delivery loop.
    /// </summary>
    public EmailDeliveryService(IEmailQueue queue, IAccountEmailSender sender,
        IEmailRecipientPolicy recipients, ILogger<EmailDeliveryService> logger)
    {
        _queue = queue;
        _sender = sender;
        _recipients = recipients;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in _queue.ReadAllAsync(stoppingToken))
        {
            var outcome = await DeliverAsync(message, stoppingToken);
            _deliveries.Add(1, new("message.kind", message.Kind.ToString()), new("outcome", outcome));
        }
    }

    private async Task<string> DeliverAsync(AccountMessage message, CancellationToken stoppingToken)
    {
        if (!_recipients.IsPermitted(message.Recipient))
        {
            _logger.LogWarning("Blocked a {MessageKind} account message to a recipient that is not permitted", message.Kind);
            return "blocked";
        }

        try
        {
            await _sender.SendAsync(message, stoppingToken);
            return "delivered";
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            // Mail server errors can quote addresses, so only the exception type is recorded.
            _logger.LogError("Failed to deliver a {MessageKind} account message: {ErrorType}", message.Kind, exception.GetType().Name);
            return "failed";
        }
    }
}

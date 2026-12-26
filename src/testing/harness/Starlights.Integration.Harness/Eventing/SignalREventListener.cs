using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;

namespace Starlights.Integration.Eventing;

internal static class SignalREventListener
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true
    };

    internal static async Task<EventListener<T>> ConnectAsync<T>(
        HttpClient browser, Uri origin, string hubPath, string eventName,
        ILogger logger, CancellationToken cancellationToken) where T : class
    {
        var listener = await ConnectAsync(browser, origin, hubPath,
            [SignalREventSubscription.For<T>(eventName)], logger, cancellationToken);
        return new EventListener<T>(listener);
    }

    internal static async Task<EventListener> ConnectAsync(
        HttpClient browser, Uri origin, string hubPath, SignalREventSubscription[] subscriptions,
        ILogger logger, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hubPath);
        ArgumentNullException.ThrowIfNull(subscriptions);
        if (subscriptions.Length == 0 || subscriptions.Any(subscription => subscription is null))
        {
            throw new ArgumentException("At least one non-null notification subscription is required.", nameof(subscriptions));
        }
        if (subscriptions.Select(subscription => subscription.EventName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != subscriptions.Length
            || subscriptions.Select(subscription => subscription.PayloadType).Distinct().Count() != subscriptions.Length)
        {
            throw new ArgumentException("Notification method names and payload types must be unique.", nameof(subscriptions));
        }
        var address = new Uri(origin, hubPath);
        BrowserClientHandler.ValidateOrigin(address, origin);
        var connection = new HubConnectionBuilder()
            .WithUrl(address, options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = handler =>
                {
                    handler.Dispose();
                    return new BrowserClientHandler(browser, origin);
                };
            })
            .Build();
        var listener = new EventListener(cancellationToken, logger, connection.DisposeAsync);
        foreach (var subscription in subscriptions)
        {
            connection.On<JsonElement>(subscription.EventName, payload =>
            {
                try
                {
                    listener.Record(payload.Deserialize(subscription.PayloadType, _json)
                        ?? throw new JsonException("The notification payload is null."));
                }
                catch (Exception exception) when (exception is JsonException or ArgumentException or NotSupportedException)
                {
                    listener.Fail(exception);
                }
            });
        }
        connection.Closed += exception =>
        {
            listener.Fail(exception ?? new IOException("The notification connection closed before observation completed."));
            return Task.CompletedTask;
        };
        var started = false;
        try
        {
            await connection.StartAsync(cancellationToken);
            started = true;
            return listener;
        }
        finally
        {
            if (!started)
            {
                await listener.DisposeAsync();
            }
        }
    }
}

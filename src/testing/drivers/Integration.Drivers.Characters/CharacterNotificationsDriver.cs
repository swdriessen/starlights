using Starlights.Integration.Drivers.Characters.Notifications;
using Starlights.Integration.Eventing;
using Starlights.Integration.Extensions;

namespace Starlights.Integration.Drivers.Characters;

/// <summary>
/// Connects typed listeners to the actual notifications received by an authenticated Character owner.
/// </summary>
public sealed class CharacterNotificationsDriver(IntegrationHost host) : IDriver
{
    private const string _hubPath = "/api/characters/notifications";
    private static readonly SignalREventSubscription[] _subscriptions =
    [
        SignalREventSubscription.For<CharacterCreatedNotification>("CharacterCreated"),
        SignalREventSubscription.For<CharacterChangedNotification>("CharacterChanged")
    ];

    /// <summary>
    /// Captures all supported Character notifications on one connection; dispose it before its browser.
    /// </summary>
    public Task<EventListener> ListenAsync(HttpClient browser)
    {
        return host.ListenAsync(browser, _hubPath, _subscriptions);
    }

    /// <summary>
    /// Opens a listener for one supported Character notification type using the caller's signed-in browser.
    /// </summary>
    public Task<EventListener<T>> ListenAsync<T>(HttpClient browser) where T : class
    {
        var subscription = _subscriptions.SingleOrDefault(item => item.PayloadType == typeof(T))
            ?? throw new ArgumentException($"Unsupported Character notification type: {typeof(T).Name}.");
        return host.ListenAsync<T>(browser, _hubPath, subscription.EventName);
    }
}

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Starlights.Integration.Eventing;

namespace Starlights.Integration.Extensions;

/// <summary>
/// Opens typed subscriptions to notifications delivered to integration-test browser clients.
/// </summary>
public static class ClientEventExtensions
{
    extension(IntegrationHost host)
    {
        /// <summary>
        /// Connects all declared notification contracts on one browser-authenticated subscription.
        /// </summary>
        public Task<EventListener> ListenAsync(
            HttpClient browser, string hubPath, params SignalREventSubscription[] subscriptions)
        {
            ArgumentNullException.ThrowIfNull(browser);
            var origin = host.GetBrowserOrigin(browser);
            var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger<EventListener>();
            return SignalREventListener.ConnectAsync(browser, origin, hubPath, subscriptions, logger, host.CancellationToken);
        }

        /// <summary>
        /// Connects a typed listener using a browser created by this host. Dispose it before the browser and host.
        /// </summary>
        public Task<EventListener<T>> ListenAsync<T>(HttpClient browser, string hubPath, string eventName) where T : class
        {
            ArgumentNullException.ThrowIfNull(browser);
            var origin = host.GetBrowserOrigin(browser);
            var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger<EventListener<T>>();
            return SignalREventListener.ConnectAsync<T>(browser, origin, hubPath, eventName, logger, host.CancellationToken);
        }
    }
}

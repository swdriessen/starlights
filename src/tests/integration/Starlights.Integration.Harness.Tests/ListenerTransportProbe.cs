using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace Starlights.Integration.Harness.Tests;

internal sealed class ListenerTransportProbe : IStartupFilter
{
    private int _antiforgeryRequests;
    private int _foreignRequests;
    private int _notificationNegotiations;
    private volatile bool _disconnect;

    internal int AntiforgeryRequests => Volatile.Read(ref _antiforgeryRequests);

    internal int ForeignRequests => Volatile.Read(ref _foreignRequests);

    internal int NotificationNegotiations => Volatile.Read(ref _notificationNegotiations);

    internal void DisconnectListeners()
    {
        _disconnect = true;
    }

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return app =>
        {
            app.Use(async (context, following) =>
            {
                if (context.Request.Host.Host != "localhost")
                {
                    Interlocked.Increment(ref _foreignRequests);
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    return;
                }
                if (context.Request.Path == "/api/identity/antiforgery")
                {
                    Interlocked.Increment(ref _antiforgeryRequests);
                }
                if (context.Request.Path == "/api/characters/notifications/negotiate")
                {
                    Interlocked.Increment(ref _notificationNegotiations);
                }
                if (context.Request.Path == "/listener-probe/negotiate")
                {
                    await context.Response.WriteAsJsonAsync(new { url = "https://elsewhere.invalid/listener-probe" });
                    return;
                }

                var poll = context.Request.Method == "GET"
                    && context.Request.Path == "/api/characters/notifications";
                if (poll && _disconnect)
                {
                    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    return;
                }
                await following(context);
            });
            next(app);
        };
    }
}

using Starlights.Integration.Drivers.Identity;
using Starlights.Integration.Eventing;

namespace Starlights.Integration.Acceptance.Tests;

/// <summary>
/// Holds account clients, the signed-in session and notification listener for one scenario.
/// </summary>
public sealed class ScenarioSessionContext
{
    /// <summary>
    /// Gets or sets the scenario's signed-in session.
    /// </summary>
    public IdentitySession? Session { get; set; }

    /// <summary>
    /// Gets or sets the scenario's anonymous account API client.
    /// </summary>
    public HttpClient? AnonymousClient { get; set; }

    /// <summary>
    /// Gets or sets the scenario's Character notification listener.
    /// </summary>
    public EventListener? Events { get; set; }

    /// <summary>
    /// Gets the authenticated client, requiring the sign-in step to have run.
    /// </summary>
    public HttpClient Client
    {
        get
        {
            if (Session is null)
            {
                throw new InvalidOperationException("The scenario has not signed in a user.");
            }

            return Session.Client;
        }
    }

    /// <summary>
    /// Disposes the listener before its session.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        try
        {
            if (Events is not null)
            {
                await Events.DisposeAsync();
            }
        }
        finally
        {
            try
            {
                if (Session is not null)
                {
                    await Session.DisposeAsync();
                }
            }
            finally
            {
                AnonymousClient?.Dispose();
            }
        }
    }
}

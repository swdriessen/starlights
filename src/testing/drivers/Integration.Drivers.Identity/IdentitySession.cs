namespace Starlights.Integration.Drivers.Identity;

/// <summary>
/// Owns a signed-in browser session for an integration test.
/// </summary>
public sealed class IdentitySession : IAsyncDisposable
{
    private int _disposed;

    internal IdentitySession(string username, Guid accountId, HttpClient client)
    {
        Username = username;
        AccountId = accountId;
        Client = client;
    }

    /// <summary>
    /// Gets the username associated with the session.
    /// </summary>
    public string Username { get; }

    /// <summary>
    /// Gets the persisted account identifier associated with the session.
    /// </summary>
    public Guid AccountId { get; }

    /// <summary>
    /// Gets the cookie-aware browser client owned by this session.
    /// </summary>
    public HttpClient Client { get; }

    /// <summary>
    /// Disposes the browser client owned by this session.
    /// </summary>
    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            Client.Dispose();
        }

        return ValueTask.CompletedTask;
    }
}

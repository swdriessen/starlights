namespace Starlights.Modules.Identity.Accounts;

internal interface IPendingRegistrations
{
    /// <summary>
    /// Deletes expired registrations, releasing their usernames and addresses.
    /// </summary>
    Task ReleaseExpiredAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a pending registration that holds an address someone else has proven they own.
    /// </summary>
    Task DisplaceAsync(string normalizedEmail, CancellationToken cancellationToken);
}

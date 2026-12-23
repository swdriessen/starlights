using Microsoft.EntityFrameworkCore;
using Starlights.Modules.Identity.Data;

namespace Starlights.Modules.Identity.Accounts;

/// <summary>
/// Deletes only rows that are still pending when the database evaluates the condition, so an account confirmed at
/// the same moment is never removed.
/// </summary>
internal sealed class PendingRegistrations(IdentityContext context, TimeProvider time) : IPendingRegistrations
{
    public Task ReleaseExpiredAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        return context.Users.Where(user => user.RegistrationExpiresAtUtc <= now).ExecuteDeleteAsync(cancellationToken);
    }

    public Task DisplaceAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        return context.Users
            .Where(user => user.NormalizedEmail == normalizedEmail && user.RegistrationExpiresAtUtc != null)
            .ExecuteDeleteAsync(cancellationToken);
    }
}

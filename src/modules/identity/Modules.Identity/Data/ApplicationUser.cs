using Microsoft.AspNetCore.Identity;

namespace Starlights.Modules.Identity.Data;

internal sealed class ApplicationUser : IdentityUser<Guid>
{
    public bool IsDisabled { get; set; }

    /// <summary>
    /// Gets or sets when an unconfirmed registration expires, in UTC. A value marks a pending registration, which
    /// can never sign in and so owns nothing; only these accounts may expire or be replaced.
    /// </summary>
    public DateTime? RegistrationExpiresAtUtc { get; set; }

    public bool IsPendingRegistration => RegistrationExpiresAtUtc is not null;

    public bool HasExpired(TimeProvider time)
    {
        return RegistrationExpiresAtUtc <= time.GetUtcNow().UtcDateTime;
    }
}

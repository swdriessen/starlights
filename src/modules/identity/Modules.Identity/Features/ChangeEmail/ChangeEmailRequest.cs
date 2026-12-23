using System.ComponentModel.DataAnnotations;

namespace Starlights.Modules.Identity.Features.ChangeEmail;

/// <summary>
/// Requests a new email address for the signed-in account.
/// </summary>
public sealed record ChangeEmailRequest
{
    /// <summary>
    /// Gets the address to confirm.
    /// </summary>
    [Required, MaxLength(256)]
    public required string NewEmail { get; init; }

    /// <summary>
    /// Gets the current password.
    /// </summary>
    [Required, MaxLength(1024)]
    public required string Password { get; init; }
}

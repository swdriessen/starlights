using System.ComponentModel.DataAnnotations;

namespace Starlights.Modules.Identity.Features.ChangePassword;

/// <summary>
/// Replaces the signed-in account's password.
/// </summary>
public sealed record ChangePasswordRequest
{
    /// <summary>
    /// Gets the current password.
    /// </summary>
    [Required, MaxLength(1024)]
    public required string CurrentPassword { get; init; }

    /// <summary>
    /// Gets the new password.
    /// </summary>
    [Required, MaxLength(1024)]
    public required string NewPassword { get; init; }
}

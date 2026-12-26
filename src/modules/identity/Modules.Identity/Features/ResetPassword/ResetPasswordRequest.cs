using System.ComponentModel.DataAnnotations;

namespace Starlights.Modules.Identity.Features.ResetPassword;

/// <summary>
/// Sets a new password using an emailed link.
/// </summary>
public sealed record ResetPasswordRequest
{
    /// <summary>
    /// Gets the account identifier from the emailed link.
    /// </summary>
    public required Guid UserId { get; init; }

    /// <summary>
    /// Gets the token from the emailed link.
    /// </summary>
    [Required, MaxLength(4096)]
    public required string Token { get; init; }

    /// <summary>
    /// Gets the new password.
    /// </summary>
    [Required, MaxLength(1024)]
    public required string NewPassword { get; init; }
}

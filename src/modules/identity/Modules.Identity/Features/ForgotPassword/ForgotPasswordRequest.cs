using System.ComponentModel.DataAnnotations;

namespace Starlights.Modules.Identity.Features.ForgotPassword;

/// <summary>
/// Requests a password reset link.
/// </summary>
public sealed record ForgotPasswordRequest
{
    /// <summary>
    /// Gets the account's email address.
    /// </summary>
    [Required, MaxLength(256)]
    public required string Email { get; init; }
}

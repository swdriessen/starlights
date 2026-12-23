using System.ComponentModel.DataAnnotations;

namespace Starlights.Modules.Identity.Features.ConfirmEmail;

/// <summary>
/// Confirms a registration's email address.
/// </summary>
public sealed record ConfirmEmailRequest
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
    /// Gets the password chosen during registration.
    /// </summary>
    [Required, MaxLength(1024)]
    public required string Password { get; init; }
}

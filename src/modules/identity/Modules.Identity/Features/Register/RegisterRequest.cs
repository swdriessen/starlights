using System.ComponentModel.DataAnnotations;

namespace Starlights.Modules.Identity.Features.Register;

/// <summary>
/// Describes a new self-service account.
/// </summary>
public sealed record RegisterRequest
{
    /// <summary>
    /// Gets the unique username, without '@'.
    /// </summary>
    [Required, MaxLength(256)]
    public required string Username { get; init; }

    /// <summary>
    /// Gets the unique email address to confirm.
    /// </summary>
    [Required, MaxLength(256)]
    public required string Email { get; init; }

    /// <summary>
    /// Gets the account password.
    /// </summary>
    [Required, MaxLength(1024)]
    public required string Password { get; init; }
}

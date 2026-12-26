using System.ComponentModel.DataAnnotations;

namespace Starlights.Modules.Identity.Features.ConfirmEmailChange;

/// <summary>
/// Confirms a requested email address.
/// </summary>
public sealed record ConfirmEmailChangeRequest
{
    /// <summary>
    /// Gets the account identifier from the emailed link.
    /// </summary>
    public required Guid UserId { get; init; }

    /// <summary>
    /// Gets the new address from the emailed link.
    /// </summary>
    [Required, MaxLength(256)]
    public required string NewEmail { get; init; }

    /// <summary>
    /// Gets the token from the emailed link.
    /// </summary>
    [Required, MaxLength(4096)]
    public required string Token { get; init; }
}

using System.ComponentModel.DataAnnotations;

namespace Starlights.Modules.Identity.Features.ResendConfirmation;

/// <summary>
/// Requests another confirmation link.
/// </summary>
public sealed record ResendConfirmationRequest
{
    /// <summary>
    /// Gets the registered email address.
    /// </summary>
    [Required, MaxLength(256)]
    public required string Email { get; init; }
}

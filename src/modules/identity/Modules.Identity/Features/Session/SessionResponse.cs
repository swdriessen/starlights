namespace Starlights.Modules.Identity.Features.Session;

/// <summary>Identifies the currently authenticated account without exposing credentials.</summary>
/// <param name="UserId">The stable account identifier used for resource ownership.</param>
/// <param name="Username">The account's current username.</param>
/// <param name="Email">The account's email address, when it has one.</param>
public sealed record SessionResponse(Guid UserId, string Username, string? Email);

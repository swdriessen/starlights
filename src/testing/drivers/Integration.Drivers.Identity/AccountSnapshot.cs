namespace Starlights.Integration.Drivers.Identity;

/// <summary>
/// Persisted account facts exposed to isolated integration scenarios.
/// </summary>
public sealed record AccountSnapshot(
    string Username,
    string? Email,
    bool EmailConfirmed,
    bool IsPendingRegistration,
    bool IsDisabled,
    bool? PasswordMatches);

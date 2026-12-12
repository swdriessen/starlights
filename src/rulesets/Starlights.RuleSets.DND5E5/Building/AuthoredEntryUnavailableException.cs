namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Indicates that the requested retained class entry is not active.</summary>
public sealed class AuthoredEntryUnavailableException : ArgumentException
{
    /// <summary>Creates an unavailable-entry error.</summary>
    public AuthoredEntryUnavailableException() : base("The authored class entry is unavailable.")
    {
    }
}

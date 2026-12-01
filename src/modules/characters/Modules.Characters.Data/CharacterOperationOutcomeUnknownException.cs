namespace Starlights.Modules.Characters.Data;

/// <summary>Indicates that storage could not resolve a preview commit outcome by reading its original key.</summary>
public sealed class CharacterOperationOutcomeUnknownException : Exception
{
    /// <summary>Creates a visible unknown-outcome error without encouraging a replacement operation identity.</summary>
    public CharacterOperationOutcomeUnknownException(Exception innerException)
        : base("The operation commit outcome is unknown. Retry or inspect the same operation identity.", innerException)
    {
    }
}

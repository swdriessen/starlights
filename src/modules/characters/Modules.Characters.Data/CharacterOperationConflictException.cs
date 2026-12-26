namespace Starlights.Modules.Characters.Data;

/// <summary>Raised when an operation key is already reserved for a different request or lifecycle route.</summary>
public sealed class CharacterOperationConflictException : Exception
{
    /// <summary>Creates a conflict without exposing private operation payloads.</summary>
    public CharacterOperationConflictException()
        : base("The operation identity is already reserved for a different request or lifecycle state.")
    {
    }
}

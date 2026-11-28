namespace Starlights.Modules.Characters.Domain.Characters;

/// <summary>Identifies positively detected malformed or unsupported persisted Character state.</summary>
public class InvalidCharacterStateException(string message, Exception? innerException = null)
    : Exception(message, innerException);

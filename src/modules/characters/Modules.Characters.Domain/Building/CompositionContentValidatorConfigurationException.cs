namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>Reports missing or inconsistent persisted-composition validator configuration.</summary>
public sealed class CompositionContentValidatorConfigurationException : InvalidOperationException
{
    /// <summary>Creates a validator-configuration failure with a safe diagnostic message.</summary>
    public CompositionContentValidatorConfigurationException(string message)
        : base(message)
    {
    }

    /// <summary>Creates a validator-configuration failure with its underlying cause.</summary>
    public CompositionContentValidatorConfigurationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

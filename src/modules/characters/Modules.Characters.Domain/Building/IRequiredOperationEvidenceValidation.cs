namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>Requires operation evidence validation for an exact content binding.</summary>
public interface IRequiredOperationEvidenceValidation
{
    /// <summary>Gets the required existing validator key, or null when evidence is not required.</summary>
    CharacterCapabilityKey? RequiredOperationEvidenceValidatorFor(CharacterContentBinding content);
}

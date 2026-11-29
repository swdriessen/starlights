namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>Resolves the optional policy for an exact saved Ruleset binding.</summary>
public interface ICharacterCompositionReconcilerResolver
{
    /// <summary>Returns the bound reconciler, or null when no capability is advertised.</summary>
    ICharacterCompositionReconciler? Resolve(string rulesetId, CharacterContentBinding content, Type compositionType);
}

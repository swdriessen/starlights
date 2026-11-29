namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>A server-bound, Ruleset-owned composition edit for one exact content binding.</summary>
/// <typeparam name="TCommand">The statically selected command type.</typeparam>
public interface ICharacterCompositionEdit<in TCommand>
{
    /// <summary>Gets the Ruleset owning this edit.</summary>
    string RulesetId { get; }

    /// <summary>Gets the exact content binding supported by this edit.</summary>
    CharacterContentBinding Content { get; }

    /// <summary>Creates an uncommitted candidate from the authoritative composition.</summary>
    ICharacterComposition Apply(ICharacterComposition before, TCommand command);
}

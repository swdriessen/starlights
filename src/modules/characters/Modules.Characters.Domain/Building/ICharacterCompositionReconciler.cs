namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>
/// Reconciles an uncommitted composition candidate using Ruleset-owned policy.
/// </summary>
public interface ICharacterCompositionReconciler
{
    /// <summary>Gets the Ruleset that owns the policy.</summary>
    string RulesetId { get; }

    /// <summary>Gets the exact content binding that owns the policy.</summary>
    CharacterContentBinding Content { get; }

    /// <summary>Reconciles two in-memory compositions without persistence or external effects.</summary>
    ICharacterComposition Reconcile(
        ICharacterComposition before,
        ICharacterComposition candidate,
        CompositionEditContext context);
}

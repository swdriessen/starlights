using System.Diagnostics;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters.Eventing;
using Starlights.Modules.Characters.Domain.Components;
using Starlights.Platform.Domain;
using Starlights.Platform.Eventing;
using Starlights.Platform.SourceGenerators.Entities.Attributes;

namespace Starlights.Modules.Characters.Domain.Characters;

/// <summary>
/// Represents a character in the system.
/// </summary>
[Entity]
[DebuggerDisplay("Id = {Id}, Name = {Name}")]
public sealed class Character : AggregateRoot<CharacterId>
{
    private readonly List<CharacterComponentBase> _components = [];
    private EditAcceptanceCandidate? _preparedFor;
    private bool _canInitializeNavigation;

    private Character(string name)
        : base(CharacterId.New())
    {
        Name = name;
    }

    /// <summary>
    /// Gets the collection of components associated with the character.
    /// </summary>
    public IReadOnlyCollection<CharacterComponentBase> Components => _components.AsReadOnly();

    /// <summary>
    /// Gets the name of the character.
    /// </summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the account owning this Character.</summary>
    public Guid OwnerId
    {
        get; private set;
    }

    /// <summary>Gets the canonical Ruleset, or null for a retained legacy Character.</summary>
    public string? RulesetId
    {
        get; private set;
    }

    /// <summary>Gets validated initialization state, when loaded for a Ruleset-based build.</summary>
    public CharacterBuild? Build
    {
        get; private set;
    }

    /// <summary>Gets the saved stage and optional personal details, or null for a legacy row.</summary>
    public CharacterNavigation? Navigation
    {
        get; private set;
    }

    /// <summary>Creates a valid incomplete Character without starting legacy background processing.</summary>
    public static Character Create(Guid ownerId, string? name, CharacterBuild build)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("An authenticated owner is required.", nameof(ownerId));
        }

        if (name?.Length > 100)
        {
            throw new ArgumentException("Character name cannot exceed 100 characters.", nameof(name));
        }

        return new Character(string.IsNullOrWhiteSpace(name) ? "The Nameless One" : name)
        {
            OwnerId = ownerId,
            RulesetId = build.RulesetId,
            Build = build,
            _canInitializeNavigation = true
        };
    }

    /// <summary>Reconstitutes authoritative state without initialization or new domain events.</summary>
    public static Character Reconstitute(CharacterId id, Guid ownerId, string name, CharacterBuild build,
        CharacterNavigation? navigation = null)
    {
        var character = Create(ownerId, name, build);
        return new Character(id, character.Name)
        {
            OwnerId = ownerId,
            RulesetId = build.RulesetId,
            Build = build,
            Navigation = navigation?.Validate()
        };
    }

    private Character(CharacterId id, string name) : base(id)
    {
        Name = name;
    }

    /// <summary>Records a validated Choice through the selected Ruleset's policy.</summary>
    public void RecordChoice(ICharacterBuildRules rules, string selectionId, IReadOnlyList<string> answers,
        EditAcceptanceCandidate acceptance, ICharacterCompositionReconciler? reconciler = null)
    {
        ReplaceBuild(rules, () => rules.RecordChoice(Build!.Composition, selectionId, answers),
            reconciler, new(CompositionEditKind.Choice, selectionId, acceptance));
    }

    /// <summary>Records optional candidate Source restrictions through the pinned Ruleset.</summary>
    public void SetSourceRestrictions(ICharacterBuildRules rules, IReadOnlyList<string> sourceIds,
        EditAcceptanceCandidate acceptance, ICharacterCompositionReconciler? reconciler = null)
    {
        ReplaceBuild(rules, () => rules.SetSourceRestrictions(Build!.Composition, sourceIds),
            reconciler, new(CompositionEditKind.SourceRestriction, null, acceptance));
    }

    /// <summary>Records or clears one offered Character Option override through the pinned Ruleset.</summary>
    public void SetCharacterOptionOverride(ICharacterBuildRules rules, string offerId, bool? enabled,
        EditAcceptanceCandidate acceptance, ICharacterCompositionReconciler? reconciler = null)
    {
        ReplaceBuild(rules, () => rules.SetCharacterOptionOverride(Build!.Composition, offerId, enabled),
            reconciler, new(CompositionEditKind.OptionOverride, null, acceptance));
    }

    /// <summary>Assigns validated ability inputs without exposing mutable Ruleset parts.</summary>
    public void AssignAbilityScores(ICharacterBuildRules rules, IReadOnlyDictionary<string, int> inputs,
        EditAcceptanceCandidate acceptance, ICharacterCompositionReconciler? reconciler = null)
    {
        ReplaceBuild(rules, () => rules.AssignAbilities(Build!.Composition, inputs),
            reconciler, new(CompositionEditKind.AbilityInput, null, acceptance));
    }

    /// <summary>Changes ability generation through the selected Ruleset without exposing mutable state.</summary>
    public void ChangeAbilityGeneration(ICharacterAbilityGenerationRules rules, string method, bool reroll,
        EditAcceptanceCandidate acceptance, ICharacterCompositionReconciler? reconciler = null)
    {
        ReplaceBuild(rules, () => rules.ChangeAbilityGeneration(Build!.Composition, method, reroll),
            reconciler, new(CompositionEditKind.AbilityGeneration, null, acceptance));
    }

    /// <summary>Claims a starting package once, separately from the selected option.</summary>
    public void ClaimEquipment(ICharacterBuildRules rules, string selectionId,
        EditAcceptanceCandidate acceptance, ICharacterCompositionReconciler? reconciler = null)
    {
        ReplaceBuild(rules, () => rules.ClaimEquipment(Build!.Composition, selectionId),
            reconciler, new(CompositionEditKind.EquipmentClaim, null, acceptance));
    }

    /// <summary>Allocates owned armor and a weapon using the Ruleset's equipment rules.</summary>
    public void Equip(ICharacterBuildRules rules, string? armorId, string? weaponId,
        EditAcceptanceCandidate acceptance, ICharacterCompositionReconciler? reconciler = null)
    {
        ReplaceBuild(rules, () => rules.Equip(Build!.Composition, armorId, weaponId),
            reconciler, new(CompositionEditKind.EquipmentAllocation, null, acceptance));
    }

    /// <summary>Applies a named, server-bound capability edit as one validated composition change.</summary>
    public void ApplyCompositionEdit<TCommand>(
        ICharacterBuildRules rules,
        ICharacterCompositionEdit<TCommand> edit,
        TCommand command,
        EditAcceptanceCandidate acceptance,
        ICharacterCompositionReconciler reconciler)
    {
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentNullException.ThrowIfNull(reconciler);
        var build = Build ?? throw new InvalidOperationException("Legacy Characters do not support build actions.");
        if (rules.Id != build.RulesetId || edit.RulesetId != build.RulesetId || edit.Content != build.Content)
        {
            throw new InvalidOperationException("The capability edit does not match the Character's pinned content.");
        }

        ReplaceBuild(rules, () => edit.Apply(build.Composition, command),
            reconciler, new(CompositionEditKind.CapabilityEdit, null, acceptance));
    }

    /// <summary>Initializes navigation on a newly created, unprepared Character.</summary>
    public void InitializeNavigation(string firstStageId)
    {
        if (!_canInitializeNavigation || _preparedFor is not null)
        {
            throw new InvalidOperationException("Navigation initialization is only available during Character creation.");
        }

        Navigation ??= CharacterNavigation.Initial(firstStageId);
        _canInitializeNavigation = false;
    }

    /// <summary>Ensures navigation is available for a proposed edit.</summary>
    public void EnsureNavigation(string firstStageId, EditAcceptanceCandidate acceptance)
    {
        CheckPreparation(acceptance);
        Navigation ??= CharacterNavigation.Initial(firstStageId);
        Stamp(acceptance);
    }

    /// <summary>Records a Ruleset-validated stage position.</summary>
    public void SetLastStage(string stageId, EditAcceptanceCandidate acceptance)
    {
        CheckPreparation(acceptance);
        if (Navigation is null || string.IsNullOrWhiteSpace(stageId))
        {
            throw new ArgumentException("A valid navigation state and stage are required.", nameof(stageId));
        }

        Navigation = (Navigation with { LastStageId = stageId }).Validate();
        Stamp(acceptance);
    }

    /// <summary>Records bounded optional personal details without changing build completion.</summary>
    public void SetDetails(CharacterDetails details, EditAcceptanceCandidate acceptance)
    {
        CheckPreparation(acceptance);
        ArgumentNullException.ThrowIfNull(details);
        if (Navigation is null)
        {
            throw new InvalidOperationException("Character navigation must be initialized before editing details.");
        }

        details.Validate();
        Navigation = (Navigation with { Details = details }).Validate();
        Stamp(acceptance);
    }

    /// <summary>Names an initialized Character without affecting its identity.</summary>
    public void Rename(string name, EditAcceptanceCandidate acceptance)
    {
        CheckPreparation(acceptance);
        if (Build is null || string.IsNullOrWhiteSpace(name) || name.Length > 100)
        {
            throw new ArgumentException("A Character name must contain 1 to 100 characters.", nameof(name));
        }

        Name = name;
        Stamp(acceptance);
    }

    /// <summary>Tests whether this in-memory Character was prepared for the supplied edit.</summary>
    public bool IsPreparedFor(EditAcceptanceCandidate acceptance)
    {
        ArgumentNullException.ThrowIfNull(acceptance);
        return _preparedFor == acceptance;
    }

    private void ReplaceBuild(ICharacterBuildRules rules, Func<ICharacterComposition> operation,
        ICharacterCompositionReconciler? reconciler, CompositionEditContext context)
    {
        CheckPreparation(context.Acceptance);
        var build = Build ?? throw new InvalidOperationException("Legacy Characters do not support build actions.");
        if (rules.RulesetId != build.RulesetId || rules.Content != build.Content)
        {
            throw new InvalidOperationException("The build policy does not match the Character's pinned content.");
        }

        if (rules.RequiresCompositionReconciliation && reconciler is null)
        {
            throw new InvalidOperationException("The Character's pinned content requires composition reconciliation.");
        }

        if (reconciler is not null && (reconciler.RulesetId != build.RulesetId || reconciler.Content != build.Content))
        {
            throw new InvalidOperationException("The reconciler does not match the Character's pinned content.");
        }

        var composition = operation();
        if (reconciler is not null)
        {
            composition = reconciler.Reconcile(build.Composition, composition, context);
        }

        Build = new CharacterBuild(rules, build.Content, composition);
        Stamp(context.Acceptance);
    }

    private void CheckPreparation(EditAcceptanceCandidate acceptance)
    {
        ArgumentNullException.ThrowIfNull(acceptance);
        if (_preparedFor is not null && _preparedFor != acceptance)
        {
            throw new InvalidOperationException("The Character is already prepared for a different edit.");
        }
    }

    private void Stamp(EditAcceptanceCandidate acceptance)
    {
        _preparedFor = acceptance;
        _canInitializeNavigation = false;
    }

    /// <summary>
    /// Creates a new instance of the <see cref="Character"/> class with the specified name.
    /// </summary>
    public static Character Create(string name)
    {
        var newCharacter = new Character(name);
        newCharacter.AddDomainEvent(new CharacterCreatedEvent() { CharacterId = newCharacter.Id });
        return newCharacter;
    }

    #region Components

    /// <summary>
    /// Adds a component to the character.
    /// </summary>
    public T AddComponent<T>(T component) where T : CharacterComponentBase
    {
        if (RulesetId is not null)
        {
            throw new InvalidOperationException("Legacy components cannot be attached to a Ruleset-based Character.");
        }

        if (component.ParentCharacter != Id)
        {
            throw new InvalidOperationException("Component's CharacterId does not match this Character's Id.");
        }

        _components.Add(component);
        return component;
    }

    /// <summary>
    /// Gets a single component of the specified type.
    /// </summary>
    public T GetRequiredComponent<T>() where T : CharacterComponentBase
    {
        return _components.OfType<T>().Single();
    }

    /// <summary>
    /// Gets all components of the specified type.
    /// </summary>
    public IEnumerable<T> GetComponents<T>() where T : CharacterComponentBase
    {
        return _components.OfType<T>();
    }

    /// <summary>
    /// Executes an action on a component of the specified type and adds any resulting domain events.
    /// </summary>
    public T UpdateComponent<T>(Action<T, IEventRecorder> component) where T : CharacterComponentBase
    {
        var existingComponent = GetRequiredComponent<T>();
        component(existingComponent, new EventRecorder(this));
        return existingComponent;
    }

    /// <summary>
    /// Executes an action on a component of the specified type and adds any resulting domain events.
    /// </summary>
    public void UpdateComponents<T1, T2>(Action<T1, T2, IEventRecorder> component)
        where T1 : CharacterComponentBase
        where T2 : CharacterComponentBase
    {
        var existingComponent1 = GetRequiredComponent<T1>();
        var existingComponent2 = GetRequiredComponent<T2>();
        component(existingComponent1, existingComponent2, new EventRecorder(this));
    }

    private sealed class EventRecorder : IEventRecorder
    {
        private readonly Character _character;

        public EventRecorder(Character character)
        {
            _character = character;
        }

        public void AddDomainEvent(IDomainEvent domainEvent)
        {
            _character.AddDomainEvent(domainEvent);
        }
    }

    #endregion
}

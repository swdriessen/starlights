using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.Core.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Binds the parsed F05 Fighter progression to its exact neutral capability contract.
/// </summary>
public sealed class CharacterAdvancementCapabilityProvider : ICharacterCapabilityProvider,
    ICharacterCompositionReconciler, IPersistedCompositionContentValidator
{
    private readonly ContentPack? _pack;
    private readonly FighterAdvancementLifecycle? _lifecycle;
    private readonly FighterAdvancementReferenceValidator? _referenceValidator;
    private readonly string? _validatedRawPackSha256;

    /// <summary>The stable host mapping identity for the DND5E5 advancement adapter.</summary>
    public const string F05AdapterId = "DND5E5.character-advancement.v1";

    /// <summary>
    /// Creates a provider for the parsed Fighter advancement declaration and exact F05 binding.
    /// </summary>
    public CharacterAdvancementCapabilityProvider(
        CharacterCapabilityKey key,
        string expectedRawPackSha256,
        FighterAdvancementProperty advancement,
        ContentPack? pack = null)
    {
        if (key.RulesetId != "DND5E5"
            || key.PackId != "srd-5.2.1-f05"
            || key.PackVersion != "1.0.0"
            || key.CharacterElementId != "srd521:character:default"
            || key.CapabilityId != "character-advancement"
            || key.ContractVersion != 1
            || expectedRawPackSha256 != "0739FCA0A30F7D2051252E102D0EEFE786D4A1E15920F5AA56E647CACC7F380D"
            || advancement.ClassLevels.Count != 20
            || advancement.Subclasses.Count != 1)
        {
            throw new InvalidOperationException("The DND5E5 advancement provider does not match the approved F05 binding.");
        }

        Key = key;
        ExpectedRawPackSha256 = expectedRawPackSha256;
        Advancement = advancement;
        if (pack is not null)
        {
            _referenceValidator = new FighterAdvancementReferenceValidator(
                key, expectedRawPackSha256, pack, advancement);
            _pack = pack;
            _lifecycle = new FighterAdvancementLifecycle(pack, advancement);
            _validatedRawPackSha256 = pack.RawPackSha256;
        }
    }

    /// <inheritdoc />
    public CharacterCapabilityKey Key { get; }

    /// <inheritdoc />
    public string ExpectedRawPackSha256 { get; }

    /// <inheritdoc />
    public string? ValidatedRawPackSha256 => _validatedRawPackSha256;

    /// <inheritdoc />
    public Type InterpreterType => typeof(ContentPackInterpreter);

    /// <inheritdoc />
    public Type CompositionType => typeof(CharacterComposition);

    /// <inheritdoc />
    public string AdapterId => F05AdapterId;

    /// <inheritdoc />
    public ICharacterCompositionReconciler Reconciler => this;

    /// <inheritdoc />
    public void ValidatePersistedComposition(ICharacterComposition composition)
    {
        ArgumentNullException.ThrowIfNull(composition);
        var validator = _referenceValidator
            ?? throw new CompositionContentValidatorConfigurationException(
                "The F05 provider has no digest-verified pack for persisted validation.");
        if (composition is not CharacterComposition)
        {
            throw new InvalidSavedBuildCompositionException(
                "The saved D&D Character composition has an incompatible type.");
        }

        var facts = BuildRules.Facts(composition);
        if (facts.Advancement is null)
        {
            throw new InvalidSavedBuildCompositionException(
                "The saved D&D advancement facts are missing for the exact F05 binding.");
        }

        validator.Validate(facts.Advancement);
    }

    /// <inheritdoc />
    public string RulesetId => Key.RulesetId;

    /// <inheritdoc />
    public CharacterContentBinding Content => Key.Content;

    /// <summary>Gets the strictly parsed Fighter and Champion declarations associated with this binding.</summary>
    public FighterAdvancementProperty Advancement { get; }

    /// <inheritdoc />
    public ICharacterComposition Reconcile(
        ICharacterComposition before,
        ICharacterComposition candidate,
        CompositionEditContext context)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(context);

        if (before is not CharacterComposition || candidate is not CharacterComposition)
        {
            throw new InvalidOperationException("The DND5E5 capability can reconcile only DND5E5 compositions.");
        }

        if (!Enum.IsDefined(context.Kind)
            || (context.Kind == CompositionEditKind.Choice && string.IsNullOrWhiteSpace(context.SelectionId))
            || (context.Kind != CompositionEditKind.Choice && context.SelectionId is not null))
        {
            throw new InvalidOperationException("The composition edit context does not match its declared edit kind.");
        }

        if (_pack is null || _lifecycle is null)
        {
            throw new InvalidOperationException("The F05 advancement provider has no interpreted pinned content.");
        }

        var rules = new BuildRules(_pack, Key.Content);
        rules.Validate(before);
        rules.Validate(candidate);
        var beforeFacts = BuildRules.Facts(before);
        var candidateFacts = BuildRules.Facts(candidate);
        var advancementFacts = candidateFacts.Advancement
            ?? throw new InvalidSavedBuildCompositionException("The pinned F05 advancement facts are missing.");

        if (context.Kind != CompositionEditKind.CapabilityEdit
            && !SameAdvancementIntent(beforeFacts.Advancement, candidateFacts.Advancement))
        {
            throw new InvalidOperationException("A generic composition edit cannot replace DND advancement facts.");
        }

        var constitution = rules.View(candidate).Abilities
            .SingleOrDefault(ability => ability.Id == "constitution");
        var constitutionModifier = constitution is { IsFallback: false, Issue: null, Modifier: not null, CalculationIssues.Count: 0 }
            ? constitution.Modifier
            : null;
        var classSelectionId = $"{Key.CharacterElementId}/class";
        var selected = candidateFacts.Choices.TryGetValue(classSelectionId, out var classAnswers)
            && classAnswers.Contains("srd521:class:fighter", StringComparer.Ordinal);
        var wasSelected = beforeFacts.Choices.TryGetValue(classSelectionId, out var priorAnswers)
            && priorAnswers.Contains("srd521:class:fighter", StringComparer.Ordinal);
        if (wasSelected != (beforeFacts.Advancement?.Entries.Count == 1))
        {
            throw new InvalidSavedBuildCompositionException("The saved Fighter Choice and entry do not agree.");
        }

        if (selected && advancementFacts.Entries.Count == 0)
        {
            if (context.Kind != CompositionEditKind.Choice || context.SelectionId != classSelectionId || wasSelected)
            {
                throw new InvalidOperationException("The Fighter entry requires its initial class Choice.");
            }

            advancementFacts = _lifecycle.StartFighter(advancementFacts, Guid.NewGuid(), classSelectionId, constitutionModifier);
        }
        else if (!selected && advancementFacts.Entries.Count != 0)
        {
            throw new ArgumentException("Changing the selected class context is not supported.");
        }
        foreach (var entry in advancementFacts.Entries.Where(entry => entry.Active).ToArray())
        {
            advancementFacts = _lifecycle.SetFighterLevel(
                advancementFacts, entry.EntryId, entry.ClassLevel, [], constitutionModifier);
        }

        var reconciledFacts = new BuildFacts(
            candidateFacts.Choices,
            candidateFacts.Inputs,
            candidateFacts.Receipts,
            candidateFacts.ArmorId,
            candidateFacts.WeaponId,
            candidateFacts.AbilityGeneration,
            candidateFacts.OptionOverrides,
            candidateFacts.SourceIds,
            advancementFacts);
        var reconciled = new CharacterComposition(((CharacterComposition)candidate).Build, reconciledFacts);
        rules.Validate(reconciled);
        return reconciled;
    }

    private static bool SameAdvancementIntent(
        FighterAdvancementFacts? left,
        FighterAdvancementFacts? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        return left.Version == right.Version
            && left.Entries.SequenceEqual(right.Entries)
            && left.HitPointGains.SequenceEqual(right.HitPointGains)
            && left.ClassChoices.Count == right.ClassChoices.Count
            && left.ClassChoices.Zip(right.ClassChoices).All(pair =>
                pair.First.EntryId == pair.Second.EntryId
                && pair.First.DecisionId == pair.Second.DecisionId
                && pair.First.GrantPath.SequenceEqual(pair.Second.GrantPath, StringComparer.Ordinal)
                && pair.First.Answers.SequenceEqual(pair.Second.Answers, StringComparer.Ordinal));
    }
}

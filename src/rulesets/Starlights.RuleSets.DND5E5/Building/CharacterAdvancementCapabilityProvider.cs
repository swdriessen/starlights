using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.Core.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Binds the parsed F05 Fighter progression to its exact neutral capability contract.
/// </summary>
public sealed class CharacterAdvancementCapabilityProvider : ICharacterCapabilityProvider,
    ICharacterCompositionReconciler, IPersistedCompositionContentValidator,
    ICharacterCompositionEdit<FighterLevelCommand>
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
        // The successor's expected digest must come from its trusted host descriptor, never the pack.
        if (key.RulesetId != "DND5E5"
            || key.PackId != "srd-5.2.1-f05"
            || key.PackVersion is not ("1.0.0" or "1.1.0")
            || key.CharacterElementId != "srd521:character:default"
            || key.CapabilityId != "character-advancement"
            || key.ContractVersion != 1
            || !FighterAdvancementReferenceValidator.IsSha256(expectedRawPackSha256)
            || (key.PackVersion == "1.0.0"
                && expectedRawPackSha256 != "0739FCA0A30F7D2051252E102D0EEFE786D4A1E15920F5AA56E647CACC7F380D")
            || (key.PackVersion == "1.1.0" && pack is null)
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

    /// <summary>
    /// Validates the complete pinned DND build before exposing advancement options.
    /// </summary>
    public void ValidateAdvancementBuild(ICharacterComposition composition)
    {
        ValidatePersistedComposition(composition);
        var pack = _pack ?? throw new InvalidOperationException("The F05 provider has no interpreted pinned content.");
        var rules = new BuildRules(pack, Key.Content);
        rules.Validate(composition);
        var facts = BuildRules.Facts(composition);
        var entries = facts.Advancement!.Entries;
        var classSelection = $"{Key.CharacterElementId}/class";
        var selected = facts.Choices.TryGetValue(classSelection, out var answers)
            && answers.Contains("srd521:class:fighter", StringComparer.Ordinal);
        if (selected != (entries.Count == 1)
            || answers is { Count: > 0 } && (answers.Count != 1 || !selected))
        {
            throw new InvalidSavedBuildCompositionException("The saved Fighter Choice and entry do not agree.");
        }
    }

    /// <summary>
    /// Reads the pinned fixed-gain options without mutating advancement facts.
    /// Returns null when the requested Fighter entry is unavailable.
    /// </summary>
    public FighterLevelOptions? ReadFixedGainOptions(
        ICharacterComposition composition, Guid entryId, int targetClassLevel)
    {
        if (entryId == Guid.Empty || targetClassLevel is < 1 or > 20)
        {
            throw new ArgumentException("A valid entry and target Fighter level are required.");
        }

        ValidateAdvancementBuild(composition);
        var facts = BuildRules.Facts(composition).Advancement!;
        var entry = facts.Entries.SingleOrDefault(candidate => Guid.Parse(candidate.EntryId) == entryId);
        if (entry is null || !entry.Active || entry.ClassElementId != "srd521:class:fighter")
        {
            return null;
        }

        var retained = facts.HitPointGains.Where(gain => gain.EntryId == entry.EntryId)
            .Select(gain => gain.ClassLevel).ToHashSet();
        var upward = targetClassLevel > entry.ClassLevel
            ? Enumerable.Range(entry.ClassLevel + 1, targetClassLevel - entry.ClassLevel).ToArray()
            : [];
        var restored = upward.Where(retained.Contains).ToArray();
        var required = upward.Where(level => !retained.Contains(level)).Select(level =>
        {
            var gain = Advancement.ClassLevels.Single(declaration => declaration.Level == level).FixedHitPointGain
                ?? throw new InvalidOperationException("The pinned Fighter level lacks a fixed gain declaration.");
            return new FighterFixedGainOption(level, gain.Base);
        }).ToArray();
        return new(entryId, entry.ClassLevel, targetClassLevel,
            Array.AsReadOnly(restored), Array.AsReadOnly(required));
    }

    /// <summary>
    /// Projects persisted gain history against an independently resolved current modifier.
    /// The caller is responsible for current-revision processing and dependency safety.
    /// </summary>
    public FighterAdvancementLifecycle.HitPointProjection ProjectHitPoints(
        ICharacterComposition composition, int? currentConstitutionModifier)
    {
        ValidateAdvancementBuild(composition);
        var lifecycle = _lifecycle ?? throw new InvalidOperationException("The F05 provider has no Fighter lifecycle.");
        return lifecycle.ProjectHitPoints(BuildRules.Facts(composition).Advancement!, currentConstitutionModifier);
    }

    /// <summary>
    /// Indicates whether live, unverified advancement intent prevents a current Constitution
    /// modifier from being established. Dormant retained answers do not contribute.
    /// </summary>
    public bool HasUnresolvedConstitutionDependencies(ICharacterComposition composition)
    {
        ValidateAdvancementBuild(composition);
        return HasUnresolvedConstitutionDependencies(BuildRules.Facts(composition).Advancement!);
    }

    /// <summary>
    /// Indicates whether a live retained class answer still needs current qualification.
    /// Invalid or dormant answers remain retained but do not contribute.
    /// </summary>
    public bool HasUnverifiedClassChoices(ICharacterComposition composition)
    {
        ValidateAdvancementBuild(composition);
        var lifecycle = _lifecycle ?? throw new InvalidOperationException("The F05 provider has no Fighter lifecycle.");
        return lifecycle.RevalidateClassChoices(BuildRules.Facts(composition).Advancement!)
            .Any(projection => projection.State == FighterAdvancementLifecycle.ClassChoiceState.Unverified);
    }

    /// <inheritdoc />
    public ICharacterComposition Apply(ICharacterComposition before, FighterLevelCommand command)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(command);
        if (command.EntryId == Guid.Empty || command.TargetClassLevel is < 1 or > 20
            || command.NewGains is null)
        {
            throw new FighterLevelEditException(FighterLevelEditException.FailureKind.InvalidInput);
        }

        ValidateAdvancementBuild(before);
        var pack = _pack ?? throw new InvalidOperationException("The F05 provider has no interpreted pinned content.");
        var lifecycle = _lifecycle ?? throw new InvalidOperationException("The F05 provider has no Fighter lifecycle.");
        var rules = new BuildRules(pack, Key.Content);
        var facts = BuildRules.Facts(before);
        if (!facts.Advancement!.Entries.Any(entry => entry.EntryId == command.EntryId.ToString("D")
                && entry.Active && entry.ClassElementId == "srd521:class:fighter"))
        {
            throw new FighterLevelEditException(FighterLevelEditException.FailureKind.EntryUnavailable);
        }

        // First build the complete target-level candidate without accepting any pending gain.
        // A restored feat can change Constitution, so the pre-edit view is not authoritative.
        FighterAdvancementFacts advancement;
        try
        {
            advancement = lifecycle.SetFighterLevel(
                facts.Advancement, command.EntryId.ToString("D"), command.TargetClassLevel,
                command.NewGains, null);
        }
        catch (ArgumentException)
        {
            throw new FighterLevelEditException(FighterLevelEditException.FailureKind.InvalidInput);
        }
        BuildFacts Copy(FighterAdvancementFacts value) => new(
            facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, value);
        var candidate = new CharacterComposition(((CharacterComposition)before).Build, Copy(advancement));
        advancement = lifecycle.SetFighterLevel(advancement, command.EntryId.ToString("D"),
            command.TargetClassLevel, [], CurrentConstitutionModifier(rules, candidate));
        candidate = new CharacterComposition(((CharacterComposition)before).Build, Copy(advancement));
        ValidateAdvancementBuild(candidate);
        return candidate;
    }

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

        var constitutionModifier = CurrentConstitutionModifier(rules, candidate);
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

    private int? CurrentConstitutionModifier(BuildRules rules, ICharacterComposition composition)
    {
        var advancement = BuildRules.Facts(composition).Advancement;
        if (advancement is { Version: 2 } && HasUnresolvedConstitutionDependencies(advancement))
        {
            return null;
        }

        var constitution = rules.View(composition).Abilities
            .SingleOrDefault(ability => ability.Id == "constitution");
        return constitution is { IsFallback: false, Issue: null, Modifier: not null, CalculationIssues.Count: 0 }
            ? constitution.Modifier
            : null;
    }

    private bool HasUnresolvedConstitutionDependencies(FighterAdvancementFacts advancement)
    {
        var lifecycle = _lifecycle ?? throw new InvalidOperationException("The F05 provider has no Fighter lifecycle.");
        var unverified = lifecycle.RevalidateClassChoices(advancement)
            .Where(projection => projection.State == FighterAdvancementLifecycle.ClassChoiceState.Unverified)
            .ToArray();
        if (advancement.Version == 1)
        {
            // Historical class answers have no successor feat declaration to establish independence.
            return unverified.Length != 0;
        }

        var pack = _pack ?? throw new InvalidOperationException("The F05 provider has no interpreted pinned content.");
        // Retained selected children and unqualified Constitution-capable feats may change the
        // modifier. Do not treat either as a current baseline before qualification/calculation.
        return unverified.Any(projection =>
            advancement.AbilityIncreases!.Any(numeric =>
                numeric.EntryId == projection.Choice.EntryId
                && numeric.DecisionId == projection.Choice.DecisionId
                && numeric.GrantPath.SequenceEqual(projection.Choice.GrantPath, StringComparer.Ordinal)
                && projection.Choice.Answers.Contains(numeric.FeatElementId, StringComparer.Ordinal))
            || projection.Choice.Answers.Any(answer => pack.Elements.TryGetValue(answer, out var feat)
                && feat.Property<FeatDefinitionProperty>()?.AbilityIncrease?.AbilityIds
                    .Contains("srd521:ability:constitution", StringComparer.Ordinal) == true));
    }

    internal static bool SameAdvancementIntent(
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
                && pair.First.Answers.SequenceEqual(pair.Second.Answers, StringComparer.Ordinal))
            && SameAbilityIncreases(left.AbilityIncreases, right.AbilityIncreases);
    }

    private static bool SameAbilityIncreases(
        IReadOnlyList<FighterAdvancementFacts.AbilityIncreaseDecision>? left,
        IReadOnlyList<FighterAdvancementFacts.AbilityIncreaseDecision>? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        return left.Count == right.Count && left.Zip(right).All(pair =>
            pair.First.EntryId == pair.Second.EntryId
            && pair.First.DecisionId == pair.Second.DecisionId
            && pair.First.FeatElementId == pair.Second.FeatElementId
            && pair.First.ChildDecisionId == pair.Second.ChildDecisionId
            && pair.First.GrantPath.SequenceEqual(pair.Second.GrantPath, StringComparer.Ordinal)
            && pair.First.Increases.SequenceEqual(pair.Second.Increases));
    }
}

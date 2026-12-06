using System.Security.Cryptography;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building.Migration;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Binds the parsed F05 Fighter progression to its exact neutral capability contract.
/// </summary>
public sealed class CharacterAdvancementCapabilityProvider : ICharacterCapabilityProvider,
    ICharacterCompositionReconciler, IContextualPersistedCompositionContentValidator,
    ICharacterCompositionEdit<FighterLevelCommand>, ICharacterCompositionEdit<FighterAbilityIncreaseCommand>,
    ICharacterCompositionEdit<FighterGainEditCommand>,
    ICharacterCompositionEdit<FighterHitPointGainCorrectionCommand>,
    ICharacterCompositionEdit<FighterWieldCommand>, ICharacterCompositionEdit<FighterClearWieldIntentCommand>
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
            || key.PackVersion is not ("1.0.0" or "1.1.0" or "1.2.0" or "1.3.0")
            || key.CharacterElementId != "srd521:character:default"
            || key.CapabilityId != "character-advancement"
            || key.ContractVersion != 1
            || !FighterAdvancementReferenceValidator.IsSha256(expectedRawPackSha256)
            || (key.PackVersion == "1.0.0"
                && expectedRawPackSha256 != "0739FCA0A30F7D2051252E102D0EEFE786D4A1E15920F5AA56E647CACC7F380D")
            || (key.PackVersion is "1.1.0" or "1.2.0" or "1.3.0" && pack is null)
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
    public void ValidatePersistedComposition(ICharacterComposition composition, CharacterCompositionValidationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.RulesetId != Key.RulesetId || context.Content != Key.Content
            || context.RawPackSha256 != ExpectedRawPackSha256
            || context.RawPackSha256 != ValidatedRawPackSha256)
        {
            throw new CompositionContentValidatorConfigurationException("The Fighter context is not bound to its verified provider.");
        }
        if (BuildRules.Facts(composition).Advancement is not { Version: 5 } advancement)
        {
            ValidatePersistedComposition(composition);
            return;
        }
        ValidateAdvancementBuild(composition);
        var baseline = advancement.MigrationBaseline!;
        var approval = baseline.Approval;
        var (entry, identity) = FighterMigrationIdentity.ForCharacter(context.CharacterId);
        if (approval.CharacterId != context.CharacterId || approval.OwnerId != context.OwnerId
            || baseline.EntryId != entry || baseline.BaselineId != identity
            || approval.Target.RulesetId != context.RulesetId || approval.Target.Content != context.Content
            || approval.Target.RawPackSha256 != context.RawPackSha256
            || approval.CommittedTargetRevision > context.Revision
            || baseline.Resolution is { } resolution && resolution.Revision > context.Revision)
        {
            throw new InvalidSavedBuildCompositionException("The Fighter migration provenance does not match the owning row.");
        }
        if (context.Acceptance is { } acceptance
            && (context.IsMigrationCandidate
                ? approval.OperationId != acceptance.OperationId
                    || approval.ExpectedSourceRevision != acceptance.ExpectedRevision
                    || approval.CommittedTargetRevision != acceptance.AcceptedRevision
                : baseline.Resolution is { } resolved && resolved.Revision == context.Revision
                    && resolved.OperationId != acceptance.OperationId))
        {
            throw new InvalidSavedBuildCompositionException("The final Fighter candidate does not match its atomic operation.");
        }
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
        ValidateAdvancementBuild(composition, allowCandidate: false);
    }

    private void ValidateAdvancementBuild(ICharacterComposition composition, bool allowCandidate)
    {
        ArgumentNullException.ThrowIfNull(composition);
        if (composition is not CharacterComposition)
        {
            throw new InvalidSavedBuildCompositionException("The saved D&D Character composition has an incompatible type.");
        }
        if (BuildRules.Facts(composition).Advancement is { Version: 5 } migrated)
        {
            (_referenceValidator ?? throw new CompositionContentValidatorConfigurationException(
                "The migration runtime requires the exact verified target.")).ValidateMigratedReferences(migrated);
        }
        else
        {
            ValidatePersistedComposition(composition);
        }
        var pack = _pack ?? throw new InvalidOperationException("The F05 provider has no interpreted pinned content.");
        var rules = new BuildRules(pack, Key.Content);
        rules.Validate(composition);
        var facts = BuildRules.Facts(composition);
        var entries = facts.Advancement!.Entries;
        var classSelection = $"{Key.CharacterElementId}/class";
        var selected = facts.Choices.TryGetValue(classSelection, out var answers)
            && answers.Contains("srd521:class:fighter", StringComparer.Ordinal);
        if (facts.Advancement.Version == 5)
        {
            if (answers is { Count: > 0 } && (answers.Count != 1 || !selected))
            {
                throw new InvalidSavedBuildCompositionException("The migrated Fighter root intent is invalid.");
            }
            if (!allowCandidate)
            {
                FighterMigrationRuntime.ValidateBefore(rules, composition, this);
            }
        }
        else if (selected != (entries.Count == 1)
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
    /// Generates the saved result for an application-roll correction. Call from the shared operation store's
    /// preview-generation callback so the unique operation key is reserved before a die is drawn.
    /// </summary>
    public FighterApplicationGainCorrectionPreview GenerateApplicationGainCorrectionPreview(
        ICharacterComposition composition,
        Guid operationId,
        Guid gainId)
    {
        ArgumentNullException.ThrowIfNull(composition);
        ValidateAdvancementBuild(composition);
        if (operationId == Guid.Empty || gainId == Guid.Empty)
        {
            throw new FighterHitPointGainCorrectionException(
                FighterHitPointGainCorrectionException.FailureKind.InvalidInput);
        }

        var advancement = BuildRules.Facts(composition).Advancement!;
        if (advancement.HitPointGains.Any(gain => gain.LastCorrectionOperationId == operationId))
        {
            throw new FighterHitPointGainCorrectionException(
                FighterHitPointGainCorrectionException.FailureKind.OperationIdentityConflict);
        }

        var target = advancement.HitPointGains.SingleOrDefault(gain => gain.GainId == gainId.ToString("D"));
        if (target is null
            || target.Role != FighterAdvancementFacts.HitPointGainRole.ClassLevelGain
            || target.ClassLevel is < 2 or > 20)
        {
            throw new FighterHitPointGainCorrectionException(
                FighterHitPointGainCorrectionException.FailureKind.GainUnavailable);
        }

        return new FighterApplicationGainCorrectionPreview(
            operationId,
            gainId,
            FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll,
            RandomNumberGenerator.GetInt32(1, Advancement.HitPointDie + 1));
    }

    /// <summary>
    /// Indicates whether live, unverified advancement intent prevents a current Constitution
    /// modifier from being established. Dormant retained answers do not contribute.
    /// </summary>
    public bool HasUnresolvedConstitutionDependencies(ICharacterComposition composition)
    {
        ValidateAdvancementBuild(composition);
        return HasUnresolvedConstitutionDependencies(BuildRules.Facts(composition));
    }

    /// <summary>
    /// Indicates whether a live retained class answer still needs current qualification.
    /// Invalid or dormant answers remain retained but do not contribute.
    /// </summary>
    public bool HasUnverifiedClassChoices(ICharacterComposition composition)
    {
        ValidateAdvancementBuild(composition);
        var lifecycle = _lifecycle ?? throw new InvalidOperationException("The F05 provider has no Fighter lifecycle.");
        var facts = BuildRules.Facts(composition);
        var rules = new BuildRules(_pack!, Key.Content);
        return lifecycle.RevalidateClassChoices(facts.Advancement!)
            .Any(projection => projection.State == FighterAdvancementLifecycle.ClassChoiceState.Unverified
                && FighterAdvancementReferenceValidator.RootMasteryRule(_pack!, projection.Choice) is null
                && !(projection.Choice.Answers.Count == 1
                    && rules.IsContributingNumericFeat(facts, projection, projection.Choice.Answers[0])));
    }

    /// <summary>Checks retained class intent against an already evaluated current view.</summary>
    public bool HasUnverifiedClassChoices(ICharacterComposition composition, BuildView view)
    {
        ValidateAdvancementBuild(composition);
        return new BuildRules(_pack!, Key.Content).HasUnverifiedClassChoices(composition, view);
    }

    /// <summary>Revalidates retained v1 choice structure without establishing eligibility or effects.</summary>
    public IReadOnlyList<FighterAdvancementLifecycle.ClassChoiceProjection> RevalidateHistoricalClassChoices(
        ICharacterComposition composition)
    {
        if (Key.PackVersion != "1.0.0")
        {
            throw new InvalidOperationException("Historical choice projection requires the exact 1.0.0 binding.");
        }

        ValidateAdvancementBuild(composition);
        var lifecycle = _lifecycle ?? throw new InvalidOperationException("The F05 provider has no Fighter lifecycle.");
        return lifecycle.RevalidateClassChoices(BuildRules.Facts(composition).Advancement!);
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
        BuildFacts Copy(FighterAdvancementFacts value)
        {
            return new(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, value, facts.WieldIntents);
        }
        var candidate = new CharacterComposition(((CharacterComposition)before).Build, Copy(advancement));
        advancement = lifecycle.SetFighterLevel(advancement, command.EntryId.ToString("D"),
            command.TargetClassLevel, [], CurrentConstitutionModifier(rules, candidate));
        candidate = new CharacterComposition(((CharacterComposition)before).Build, Copy(advancement));
        ValidateAdvancementBuild(candidate, allowCandidate: true);
        return candidate;
    }

    /// <inheritdoc />
    public ICharacterComposition Apply(ICharacterComposition before, FighterGainEditCommand command)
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

        FighterAdvancementFacts advancement;
        try
        {
            advancement = lifecycle.SetFighterLevelWithGainIntents(
                facts.Advancement, command.EntryId.ToString("D"), command.TargetClassLevel,
                command.NewGains, null);
        }
        catch (ArgumentException)
        {
            throw new FighterLevelEditException(FighterLevelEditException.FailureKind.InvalidInput);
        }

        BuildFacts Copy(FighterAdvancementFacts value)
        {
            return new(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, value, facts.WieldIntents);
        }
        var candidate = new CharacterComposition(((CharacterComposition)before).Build, Copy(advancement));
        try
        {
            advancement = lifecycle.SetFighterLevelWithGainIntents(
                advancement,
                command.EntryId.ToString("D"),
                command.TargetClassLevel,
                [],
                CurrentConstitutionModifier(rules, candidate));
        }
        catch (ArgumentException)
        {
            throw new FighterLevelEditException(FighterLevelEditException.FailureKind.InvalidInput);
        }

        candidate = new CharacterComposition(((CharacterComposition)before).Build, Copy(advancement));
        ValidateAdvancementBuild(candidate, allowCandidate: true);
        return candidate;
    }

    /// <inheritdoc />
    public ICharacterComposition Apply(
        ICharacterComposition before,
        FighterHitPointGainCorrectionCommand command)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(command);
        ValidateAdvancementBuild(before);
        var lifecycle = _lifecycle ?? throw new InvalidOperationException(
            "The F05 provider has no Fighter lifecycle.");
        var facts = BuildRules.Facts(before);
        var corrected = lifecycle.CorrectHitPointGain(
            facts.Advancement!,
            command.GainId,
            command.OperationId,
            command.Method,
            command.RawInput);

        var candidateFacts = new BuildFacts(
            facts.Choices,
            facts.Inputs,
            facts.Receipts,
            facts.ArmorId,
            facts.WeaponId,
            facts.AbilityGeneration,
            facts.OptionOverrides,
            facts.SourceIds,
            corrected,
            facts.WieldIntents);
        var candidate = new CharacterComposition(
            ((CharacterComposition)before).Build,
            candidateFacts);
        ValidateAdvancementBuild(candidate, allowCandidate: true);
        return candidate;
    }

    /// <inheritdoc />
    public ICharacterComposition Apply(ICharacterComposition before, FighterAbilityIncreaseCommand command)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(command);
        ValidateAdvancementBuild(before);
        var facts = BuildRules.Facts(before);
        var advancement = facts.Advancement!;
        if (!IsSuccessorFacts(advancement) || string.IsNullOrWhiteSpace(command.SelectionId)
            || string.IsNullOrWhiteSpace(command.FeatId) || string.IsNullOrWhiteSpace(command.ChildDecisionId)
            || !FighterChoiceIdentity.TryReadSelection(command.SelectionId, out var origin) || origin is null)
        {
            throw new FighterNumericEditException(FighterNumericEditException.FailureKind.DecisionUnavailable);
        }

        var pack = _pack ?? throw new InvalidOperationException("The F05 provider has no interpreted pinned content.");
        var lifecycle = _lifecycle ?? throw new InvalidOperationException("The F05 provider has no Fighter lifecycle.");
        var parent = lifecycle.RevalidateClassChoices(advancement).SingleOrDefault(item =>
            item.Choice.EntryId == origin.EntryId.ToString("D") && item.Choice.DecisionId == origin.DecisionId
            && item.Choice.GrantPath.SequenceEqual(origin.GrantPath, StringComparer.Ordinal));
        if (parent is null || parent.State != FighterAdvancementLifecycle.ClassChoiceState.Unverified
            || parent.Capacity is not { DeclaredCount: 1, RecordedCount: 1, ExcessCount: 0 }
            || parent.Choice.Answers.Count != 1 || parent.Choice.Answers[0] != command.FeatId
            || !pack.Elements.TryGetValue(command.FeatId, out var feat)
            || feat.Property<FeatDefinitionProperty>()?.AbilityIncrease is not { } numeric
            || numeric.Id != command.ChildDecisionId)
        {
            throw new FighterNumericEditException(FighterNumericEditException.FailureKind.DecisionUnavailable);
        }

        var rules = new BuildRules(pack, Key.Content);
        if (!rules.IsChoiceImplemented(command.SelectionId, command.FeatId))
        {
            throw new FighterNumericEditException(FighterNumericEditException.FailureKind.DependencyUnavailable);
        }

        var qualified = rules.QualifiedNumericFeatParent(before, command.SelectionId, command.FeatId);
        var qualification = rules.QualifyClassAdvancementCandidate(before, command.SelectionId, command.FeatId);
        if (qualified is null || qualification is null)
        {
            throw new FighterNumericEditException(FighterNumericEditException.FailureKind.DecisionUnavailable);
        }

        if (command.Increases is null || command.Increases.Any(increase => increase is null
                || !numeric.AbilityIds.Contains(increase.AbilityElementId, StringComparer.Ordinal))
            || command.Increases.Select(increase => increase.AbilityElementId).Distinct(StringComparer.Ordinal).Count()
                != command.Increases.Count
            || !numeric.Options.Any(option => option.Count == command.Increases.Count
                && command.Increases.All(increase => increase.Amount == option.Amount)))
        {
            throw new FighterNumericEditException(FighterNumericEditException.FailureKind.InvalidInput);
        }

        var updated = lifecycle.SetQualifiedAbilityIncrease(advancement, command.SelectionId, command.FeatId,
            command.ChildDecisionId, command.Increases, qualification, qualified,
            CharacterClassLevelContext.Resolve(facts, pack, $"{Key.Content.CharacterElementId}/class"));
        var candidate = new CharacterComposition(((CharacterComposition)before).Build,
            new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, updated, facts.WieldIntents));
        ValidateAdvancementBuild(candidate, allowCandidate: true);
        return candidate;
    }

    /// <inheritdoc />
    public ICharacterComposition Apply(ICharacterComposition before, FighterWieldCommand command)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(command);
        ValidateAdvancementBuild(before);
        if (Key.PackVersion is not ("1.2.0" or "1.3.0"))
        {
            throw new FighterWieldEditException(false);
        }

        var facts = BuildRules.Facts(before);
        if (command.WeaponOwnedItemId is null)
        {
            if (command.HandIds is not null)
            {
                throw new FighterWieldEditException(true);
            }
            return WithWield(before, facts, null, facts.WieldIntents!);
        }
        if (string.IsNullOrWhiteSpace(command.WeaponOwnedItemId)
            || command.HandIds is { Count: 0 }
            || command.HandIds?.Any(string.IsNullOrWhiteSpace) == true
            || command.HandIds is not null && command.HandIds.Distinct(StringComparer.Ordinal).Count() != command.HandIds.Count)
        {
            throw new FighterWieldEditException(true);
        }

        var rules = new BuildRules(_pack!, Key.Content);
        var offer = FighterWieldOffers.Project(rules, before).SingleOrDefault(item =>
            item.OwnedItemId == command.WeaponOwnedItemId);
        if (offer is not { State: "available", Choices: not null })
        {
            throw new FighterWieldEditException(false);
        }
        var choice = command.HandIds is null
            ? offer.AutomaticHandIds is null ? null : offer.Choices.Single(item =>
                item.HandIds.SequenceEqual(offer.AutomaticHandIds, StringComparer.Ordinal))
            : offer.Choices.SingleOrDefault(item => item.HandIds.Count == command.HandIds.Count
                && item.HandIds.ToHashSet(StringComparer.Ordinal).SetEquals(command.HandIds));
        if (choice is null)
        {
            throw new FighterWieldEditException(false);
        }

        var retained = facts.WieldIntents!.Where(item => item.OwnedItemId != command.WeaponOwnedItemId)
            .Concat([new WieldIntent(command.WeaponOwnedItemId, choice.HandIds)]).ToArray();
        return WithWield(before, facts, command.WeaponOwnedItemId, retained);
    }

    /// <inheritdoc />
    public ICharacterComposition Apply(ICharacterComposition before, FighterClearWieldIntentCommand command)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(command);
        ValidateAdvancementBuild(before);
        var facts = BuildRules.Facts(before);
        if (Key.PackVersion is not ("1.2.0" or "1.3.0") || string.IsNullOrWhiteSpace(command.OwnedItemId)
            || facts.WieldIntents?.Any(item => item.OwnedItemId == command.OwnedItemId) != true)
        {
            throw new FighterWieldEditException(false);
        }
        return WithWield(before, facts, facts.WeaponId,
            facts.WieldIntents.Where(item => item.OwnedItemId != command.OwnedItemId).ToArray());
    }

    private ICharacterComposition WithWield(ICharacterComposition before, BuildFacts facts,
        string? weaponId, IReadOnlyList<WieldIntent> intents)
    {
        var candidate = new CharacterComposition(((CharacterComposition)before).Build,
            new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, weaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, facts.Advancement, intents));
        new BuildRules(_pack!, Key.Content).Validate(candidate);
        ValidateAdvancementBuild(candidate, allowCandidate: true);
        return candidate;
    }

    /// <inheritdoc />
    public ICharacterComposition Reconcile(
        ICharacterComposition before,
        ICharacterComposition candidate,
        CompositionEditContext context)
    {
        using var activity = CharactersInstrumentation.StartActivity("Character.Build.DND5E5.Reconcile");
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(context);
        activity?.SetTag("build.edit_kind", context.Kind.ToString());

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
        if (beforeFacts.Advancement is { Version: 5 })
        {
            ValidateAdvancementBuild(before);
            ValidateAdvancementBuild(candidate, allowCandidate: true);
        }
        var advancementFacts = candidateFacts.Advancement
            ?? throw new InvalidSavedBuildCompositionException("The pinned F05 advancement facts are missing.");

        if (!SameMigrationProvenance(beforeFacts.Advancement, candidateFacts.Advancement))
        {
            throw new InvalidOperationException("A composition edit cannot replace Fighter migration provenance.");
        }

        if (context.Kind != CompositionEditKind.CapabilityEdit
            && !SameAdvancementIntent(beforeFacts.Advancement, candidateFacts.Advancement)
            && !(context.Kind == CompositionEditKind.Choice
                && IsSingleClassChoiceEdit(beforeFacts.Advancement, candidateFacts.Advancement, context.SelectionId!)))
        {
            throw new InvalidOperationException("A generic composition edit cannot replace DND advancement facts.");
        }

        if (advancementFacts.Version == 5)
        {
            candidateFacts = FighterMigrationRuntime.Reconcile(rules, candidateFacts, context.Acceptance, this);
            advancementFacts = candidateFacts.Advancement!;
            candidate = new CharacterComposition(((CharacterComposition)candidate).Build, candidateFacts);
        }
        var constitutionModifier = CurrentConstitutionModifier(rules, candidate);
        var classSelectionId = $"{Key.CharacterElementId}/class";
        var selected = candidateFacts.Choices.TryGetValue(classSelectionId, out var classAnswers)
            && classAnswers.Contains("srd521:class:fighter", StringComparer.Ordinal);
        var wasSelected = beforeFacts.Choices.TryGetValue(classSelectionId, out var priorAnswers)
            && priorAnswers.Contains("srd521:class:fighter", StringComparer.Ordinal);
        if (advancementFacts.Version != 5 && wasSelected != (beforeFacts.Advancement?.Entries.Count == 1))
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
        else if (!selected && advancementFacts.Entries.Count != 0 && advancementFacts.Version != 5)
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
            advancementFacts,
            candidateFacts.WieldIntents);
        var reconciled = new CharacterComposition(((CharacterComposition)candidate).Build, reconciledFacts);
        rules.Validate(reconciled);
        if (advancementFacts.Version == 5)
        {
            ValidateAdvancementBuild(reconciled);
        }
        return reconciled;
    }

    internal int? CurrentConstitutionModifier(BuildRules rules, ICharacterComposition composition)
    {
        var advancement = BuildRules.Facts(composition).Advancement;
        if (IsSuccessorFacts(advancement) && HasUnresolvedConstitutionDependencies(BuildRules.Facts(composition)))
        {
            return null;
        }

        var constitution = rules.View(composition).Abilities
            .SingleOrDefault(ability => ability.Id == "constitution");
        return constitution is { IsFallback: false, Issue: null, Modifier: not null, CalculationIssues.Count: 0 }
            ? constitution.Modifier
            : null;
    }

    private bool HasUnresolvedConstitutionDependencies(BuildFacts facts)
    {
        return UnresolvedConstitutionDependencies(facts).Count != 0;
    }

    internal IReadOnlyList<DiagnosticSubject> UnresolvedConstitutionDependencies(BuildFacts facts)
    {
        var advancement = facts.Advancement!;
        var lifecycle = _lifecycle ?? throw new InvalidOperationException("The F05 provider has no Fighter lifecycle.");
        var unverified = lifecycle.RevalidateClassChoices(advancement)
            .Where(projection => projection.State == FighterAdvancementLifecycle.ClassChoiceState.Unverified)
            .ToArray();
        if (Key.PackVersion == "1.0.0")
        {
            // Historical class answers have no successor feat declaration to establish independence.
            return Array.AsReadOnly(unverified.Select(projection => new DiagnosticSubject("selection",
                FighterChoiceIdentity.Selection(Guid.Parse(projection.Choice.EntryId),
                    projection.Choice.GrantPath, projection.Choice.DecisionId), null)).ToArray());
        }

        var pack = _pack ?? throw new InvalidOperationException("The F05 provider has no interpreted pinned content.");
        var rules = new BuildRules(pack, Key.Content);
        // Retained selected children and unqualified Constitution-capable feats may change the
        // modifier. Do not treat either as a current baseline before qualification/calculation.
        return Array.AsReadOnly(unverified.Where(projection =>
            !(projection.Choice.Answers.Count == 1
                && rules.IsContributingNumericFeat(facts, projection, projection.Choice.Answers[0]))
            && projection.Choice.Answers.Any(answer => pack.Elements.TryGetValue(answer, out var feat)
                && feat.Property<FeatDefinitionProperty>()?.AbilityIncrease?.AbilityIds
                    .Contains("srd521:ability:constitution", StringComparer.Ordinal) == true))
            .Select(projection => new DiagnosticSubject("selection",
                FighterChoiceIdentity.Selection(Guid.Parse(projection.Choice.EntryId),
                    projection.Choice.GrantPath, projection.Choice.DecisionId), null)).ToArray());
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
            && SameMigrationProvenance(left, right)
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

    private static bool SameMigrationProvenance(FighterAdvancementFacts? left, FighterAdvancementFacts? right)
    {
        var leftBaseline = left?.MigrationBaseline;
        var rightBaseline = right?.MigrationBaseline;
        return leftBaseline is null || rightBaseline is null
            ? leftBaseline is null && rightBaseline is null
            : leftBaseline.HasSameProvenance(rightBaseline);
    }

    private bool IsSingleClassChoiceEdit(FighterAdvancementFacts? before, FighterAdvancementFacts? after,
        string selectionId)
    {
        if (before is null || after is null || !IsSuccessorFacts(before) || !IsSuccessorFacts(after)
            || !FighterChoiceIdentity.TryReadSelection(selectionId, out var origin) || origin is null
            || !SameMigrationProvenance(before, after)
            || !before.Entries.SequenceEqual(after.Entries)
            || !before.HitPointGains.SequenceEqual(after.HitPointGains)
            || !SameAbilityIncreases(before.AbilityIncreases, after.AbilityIncreases))
        {
            return false;
        }

        static bool Other(FighterAdvancementFacts.ClassChoice choice, FighterChoiceIdentity.SelectionOrigin origin)
        {
            return choice.EntryId != origin.EntryId.ToString("D") || choice.DecisionId != origin.DecisionId
                || !choice.GrantPath.SequenceEqual(origin.GrantPath, StringComparer.Ordinal);
        }
        var oldOthers = before.ClassChoices.Where(choice => Other(choice, origin)).ToArray();
        var newOthers = after.ClassChoices.Where(choice => Other(choice, origin)).ToArray();
        return oldOthers.Length == newOthers.Length && oldOthers.Zip(newOthers).All(pair =>
            pair.First.EntryId == pair.Second.EntryId && pair.First.DecisionId == pair.Second.DecisionId
            && pair.First.GrantPath.SequenceEqual(pair.Second.GrantPath, StringComparer.Ordinal)
            && pair.First.Answers.SequenceEqual(pair.Second.Answers, StringComparer.Ordinal));
    }

    private bool IsSuccessorFacts(FighterAdvancementFacts? advancement)
    {
        return Key.PackVersion is "1.1.0" or "1.2.0" or "1.3.0"
                && (advancement is { Version: 2 or 3 or 4 } && advancement.MatchesPinnedFactVersion(2)
                    || advancement is { Version: 5 } && Key.PackVersion == "1.3.0"
                        && ValidatedRawPackSha256 == FighterMigrationBaseline.TargetPackDigest);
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

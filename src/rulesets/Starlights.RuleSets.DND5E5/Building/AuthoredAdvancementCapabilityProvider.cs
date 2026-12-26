using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Progression;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Exact-pin provider for authored D&amp;D advancement declarations.</summary>
public sealed partial class AuthoredAdvancementCapabilityProvider : ICharacterCapabilityProvider,
    ICharacterCompositionReconciler, IOperationEvidenceCompositionValidator,
    ICharacterCompositionEdit<AuthoredLevelCommand>, ICharacterCompositionEdit<AuthoredHitPointPreviewPayload>,
    ICharacterCompositionEdit<AuthoredGainCorrectionPayload>, ICharacterCompositionEdit<NumericFeatDecisionCommand>,
    ICharacterCompositionEdit<WeaponAllocationCommand>
{
    /// <summary>The generic host adapter identity.</summary>
    public const string AuthoredAdapterId = "DND5E5.character-advancement.v2";
    /// <summary>The distinct operation kind used for accepted-gain corrections.</summary>
    public const string CorrectionOperationKind = "dnd-authored-advancement-gain-correction:v1";
    private readonly ContentPack _pack;
    private readonly BuildRules _buildRules;
    private readonly Ruleset _ruleset;
    private readonly bool _numericFeatEnabled;

    /// <summary>Creates a provider from independently trusted digest and configured policy.</summary>
    public AuthoredAdvancementCapabilityProvider(CharacterCapabilityKey key, string expectedRawPackSha256,
        ContentPack pack, Ruleset ruleset, DndMechanicRegistry mechanics)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(ruleset);
        ArgumentNullException.ThrowIfNull(mechanics);
        if (key.RulesetId != "DND5E5" || key.CapabilityId != "character-advancement" || key.ContractVersion != 2
            || expectedRawPackSha256 is not { Length: 64 } || expectedRawPackSha256.Any(character => !Uri.IsHexDigit(character))
            || !StringComparer.Ordinal.Equals(pack.RawPackSha256, expectedRawPackSha256)
            || pack.PackId != key.PackId || pack.Version != key.PackVersion
            || ruleset.RequiredValidatorFor(key.Content) != key
            || ruleset.RequiredValidatorKeys.Count(item => item == key) != 1)
        {
            throw new InvalidOperationException("The authored provider does not match its trusted exact binding.");
        }
        var derived = AuthoredContentCapabilities.Derive(pack, key.Content);
        if (derived.WeaponAllocations != ruleset.SupportsWeaponAllocations(key.Content)
            || derived.NumericFeats != ruleset.RequiresNumericFeatDecisions(key.Content))
        {
            throw new InvalidOperationException("The authored provider capability policy conflicts with its content.");
        }
        _ = mechanics.Require<IHitPointGainMechanic>(HitPointGainMechanic.SupportedKey);
        Key = key;
        ExpectedRawPackSha256 = expectedRawPackSha256;
        _pack = pack;
        _ruleset = ruleset;
        _buildRules = new BuildRules(pack, key.Content, ruleset, mechanics);
        _numericFeatEnabled = ruleset.RequiresNumericFeatDecisions(key.Content);
    }

    /// <inheritdoc />
    public CharacterCapabilityKey Key { get; }
    /// <inheritdoc />
    public string ExpectedRawPackSha256 { get; }
    /// <inheritdoc />
    public string? ValidatedRawPackSha256 => _pack.RawPackSha256;
    /// <inheritdoc />
    public Type InterpreterType => typeof(ContentPackInterpreter);
    /// <inheritdoc />
    public Type CompositionType => typeof(CharacterComposition);
    /// <inheritdoc />
    public string AdapterId => AuthoredAdapterId;
    /// <inheritdoc />
    public ICharacterCompositionReconciler Reconciler => this;
    /// <inheritdoc />
    public string RulesetId => Key.RulesetId;
    /// <inheritdoc />
    public CharacterContentBinding Content => Key.Content;

    /// <summary>Reads exact declaration-backed options for one active retained entry.</summary>
    public AuthoredLevelOptions ReadLevelOptions(ICharacterComposition composition, Guid entryId, int targetLevel)
    {
        ValidatePersistedComposition(composition);
        var advancement = BuildRules.Facts(composition).AuthoredAdvancement!;
        var entry = advancement.Entries.SingleOrDefault(item => item.Active && item.EntryId == entryId)
            ?? throw new AuthoredEntryUnavailableException();
        RequireAppliedEntry(composition, advancement, entry);
        var progression = _pack.Elements[entry.ClassElementId].GetComponent<ProgressionComponent>()!;
        if (targetLevel < 1 || targetLevel > progression.Declaration.Maximum)
        {
            throw new ArgumentException("The authored target level is invalid.", nameof(targetLevel));
        }
        var starting = advancement.Gains.Single(gain => gain.EntryId == entryId && gain.Kind == "automatic-starting");
        var mechanic = _pack.Elements[starting.ElementId].Property<HitPointGainComponent>()!;
        var retained = advancement.Gains.Where(gain => gain.EntryId == entryId).ToArray();
        return new(entryId, entry.Level, targetLevel,
            Array.AsReadOnly(Enumerable.Range(1, progression.Declaration.Maximum).ToArray()),
            mechanic.Die, mechanic.Fixed, mechanic.Target, mechanic.Modifier,
            Array.AsReadOnly(retained.Where(gain => gain.AttainedLevel > entry.Level
                && gain.AttainedLevel <= targetLevel).ToArray()),
            Array.AsReadOnly(Enumerable.Range(1, targetLevel)
                .Where(level => retained.All(gain => gain.AttainedLevel != level)).ToArray()));
    }

    /// <summary>
    /// Creates a complete preview after the Character coordinator has arbitrated its operation key.
    /// </summary>
    public AuthoredHitPointPreviewPayload PrepareLevelPreview(ICharacterComposition before,
        CharacterCompositionValidationContext context, AuthoredHitPointPreviewPayload.RequestIntent intent,
        IHitPointDieRoller roller)
    {
        ArgumentNullException.ThrowIfNull(intent);
        ArgumentNullException.ThrowIfNull(roller);
        ValidatePersistedComposition(before, context);
        if (context.Acceptance is not null || intent.OperationId == Guid.Empty
            || intent.ExpectedRevision != context.Revision || intent.ExpectedContent != Content
            || intent.EntryId == Guid.Empty || intent.NewGains is null)
        {
            throw new ArgumentException("The authored preview intent is invalid.", nameof(intent));
        }
        var advancement = BuildRules.Facts(before).AuthoredAdvancement!;
        var entry = advancement.Entries.SingleOrDefault(item => item.Active && item.EntryId == intent.EntryId)
            ?? throw new AuthoredEntryUnavailableException();
        RequireAppliedEntry(before, advancement, entry);
        if (intent.TargetLevel < 1
            || _pack.Elements[entry.ClassElementId].GetComponent<ProgressionComponent>() is not { } progression
            || intent.TargetLevel > progression.Declaration.Maximum)
        {
            throw new ArgumentException("The authored target level is invalid.", nameof(intent));
        }
        var starting = advancement.Gains.Single(gain => gain.EntryId == entry.EntryId && gain.Kind == "automatic-starting");
        var mechanic = _pack.Elements[starting.ElementId].Property<HitPointGainComponent>()!;
        var required = Enumerable.Range(1, intent.TargetLevel)
            .Where(level => advancement.Gains.All(gain => gain.EntryId != entry.EntryId || gain.AttainedLevel != level))
            .ToArray();
        if (intent.NewGains.Count != required.Length
            || intent.NewGains.Any(gain => gain is null || InvalidPreviewInput(gain, mechanic.Die, mechanic.Fixed))
            || !intent.NewGains.Select(gain => gain.AttainedLevel).SequenceEqual(required)
            || !intent.NewGains.Any(gain => gain.Method == "application-roll"))
        {
            throw new ArgumentException("The authored preview inputs do not cover the new levels.", nameof(intent));
        }
        var gains = intent.NewGains.Select(input =>
        {
            var raw = input.Method == "application-roll" ? roller.Roll(mechanic.Die) : input.RawInput!.Value;
            if (raw < 1 || raw > mechanic.Die)
            {
                throw new InvalidOperationException("The Hit Point die roller returned an invalid result.");
            }
            return new AuthoredHitPointPreviewPayload.GainItem(Guid.NewGuid(), input.AttainedLevel, input.Method, raw);
        }).ToArray();
        return new AuthoredHitPointPreviewPayload(1, context.CharacterId, context.OwnerId, RulesetId, Content,
            ExpectedRawPackSha256, intent.OperationId, intent.ExpectedRevision, entry.EntryId, entry.ClassElementId,
            entry.SelectionId, starting.GrantId, starting.ElementId, intent.TargetLevel, intent, gains);
    }

    /// <summary>Creates a correction preview after the Character store arbitrates its operation key.</summary>
    public AuthoredGainCorrectionPayload PrepareGainCorrection(ICharacterComposition before,
        CharacterCompositionValidationContext context, AuthoredGainCorrectionPayload.RequestIntent intent,
        IHitPointDieRoller roller)
    {
        ArgumentNullException.ThrowIfNull(intent);
        ArgumentNullException.ThrowIfNull(roller);
        ValidatePersistedComposition(before, context);
        if (context.Acceptance is not null || intent.OperationId == Guid.Empty
            || intent.ExpectedRevision != context.Revision || intent.ExpectedContent != Content
            || intent.GainId == Guid.Empty)
        {
            throw new ArgumentException("The authored correction intent is invalid.", nameof(intent));
        }
        var facts = BuildRules.Facts(before);
        var authored = facts.AuthoredAdvancement!;
        var gain = authored.Gains.SingleOrDefault(item => item.GainId == intent.GainId)
            ?? throw new AuthoredEntryUnavailableException();
        var entry = authored.Entries.SingleOrDefault(item => item.EntryId == gain.EntryId && item.Active)
            ?? throw new AuthoredEntryUnavailableException();
        RequireAppliedEntry(before, authored, entry);
        if (gain.State is not ("accepted" or "pending") || gain.Kind == "automatic-starting"
            || gain.AttainedLevel <= 1 || gain.AttainedLevel > entry.Level)
        {
            throw new AuthoredEntryUnavailableException();
        }
        var starting = authored.Gains.Single(item => item.EntryId == entry.EntryId
            && item.Kind == "automatic-starting");
        var mechanic = _pack.Elements[starting.ElementId].Property<HitPointGainComponent>()!;
        if (intent.Method switch
            {
                "fixed" => intent.RawInput != mechanic.Fixed,
                "physical-roll" => intent.RawInput is null or < 1 || intent.RawInput > mechanic.Die,
                "application-roll" => intent.RawInput is not null,
                _ => true
            })
        {
            throw new ArgumentException("The authored correction input is invalid.", nameof(intent));
        }
        var raw = intent.Method == "application-roll" ? roller.Roll(mechanic.Die) : intent.RawInput!.Value;
        if (raw < 1 || raw > mechanic.Die)
        {
            throw new InvalidOperationException("The Hit Point die roller returned an invalid result.");
        }
        var sourceSets = DeriveSourceSets(authored);
        return new AuthoredGainCorrectionPayload(gain.State == "pending" ? 2 : 1,
            context.CharacterId, context.OwnerId, RulesetId, Content,
            ExpectedRawPackSha256, intent.OperationId, intent.ExpectedRevision, intent, entry.EntryId,
            entry.ClassElementId, entry.SelectionId, gain.GrantId, gain.ElementId, gain.AttainedLevel, gain,
            intent.Method, raw, gain.State == "pending" ? null
                : HitPointGainMechanic.AcceptedBase(raw, gain.ModifierAtGain!.Value,
                    intent.Method is "physical-roll" or "application-roll"), sourceSets);
    }

    /// <inheritdoc />
    ICharacterComposition ICharacterCompositionEdit<AuthoredGainCorrectionPayload>.Apply(
        ICharacterComposition before, AuthoredGainCorrectionPayload command)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(command);
        ValidatePersistedComposition(before);
        if (before is not CharacterComposition composition || command.Version is not (1 or 2)
            || command.OperationId == Guid.Empty || command.Content != Content || command.RulesetId != RulesetId
            || command.RawPackSha256 != ExpectedRawPackSha256 || command.OriginalIntent is null
            || command.SourcePreviewSets is null)
        {
            throw new ArgumentException("The authored correction payload does not match the trusted binding.", nameof(command));
        }
        var facts = BuildRules.Facts(before);
        var authored = facts.AuthoredAdvancement!;
        var gain = authored.Gains.SingleOrDefault(item => item.GainId == command.OriginalIntent.GainId)
            ?? throw new AuthoredEntryUnavailableException();
        var entry = authored.Entries.SingleOrDefault(item => item.EntryId == gain.EntryId && item.Active)
            ?? throw new AuthoredEntryUnavailableException();
        RequireAppliedEntry(before, authored, entry);
        var expectedSources = DeriveSourceSets(authored);
        if (command.EntryId != entry.EntryId || command.ClassElementId != entry.ClassElementId
            || command.SelectionId != entry.SelectionId || command.GrantId != gain.GrantId
            || command.ElementId != gain.ElementId || command.AttainedLevel != gain.AttainedLevel
            || command.Before != gain || gain.Kind == "automatic-starting"
            || command.Version == 1 && gain.State != "accepted"
            || command.Version == 2 && gain.State != "pending"
            || gain.AttainedLevel <= 1 || gain.AttainedLevel > entry.Level
            || !SourceSetsEqual(command.SourcePreviewSets, expectedSources)
            || command.OperationId != command.OriginalIntent.OperationId
            || command.ExpectedRevision != command.OriginalIntent.ExpectedRevision
            || command.Content != command.OriginalIntent.ExpectedContent)
        {
            throw new InvalidSavedBuildCompositionException("The authored correction no longer matches its saved gain.");
        }
        var starting = authored.Gains.Single(item => item.EntryId == entry.EntryId
            && item.Kind == "automatic-starting");
        var mechanic = _pack.Elements[starting.ElementId].Property<HitPointGainComponent>()!;
        var intent = command.OriginalIntent;
        if (intent.Method switch
            {
                "fixed" => intent.RawInput != mechanic.Fixed || command.ResolvedRawInput != mechanic.Fixed,
                "physical-roll" => intent.RawInput is null or < 1 || intent.RawInput > mechanic.Die
                    || command.ResolvedRawInput != intent.RawInput,
                "application-roll" => intent.RawInput is not null,
                _ => true
            }
            || command.ResolvedMethod != intent.Method
            || command.ResolvedRawInput < 1 || command.ResolvedRawInput > mechanic.Die
            || (command.Version == 2 ? command.ResolvedAcceptedBase is not null
                : command.ResolvedAcceptedBase != HitPointGainMechanic.AcceptedBase(command.ResolvedRawInput,
                    gain.ModifierAtGain!.Value, intent.Method is "physical-roll" or "application-roll")))
        {
            throw new InvalidSavedBuildCompositionException("The authored correction result is invalid.");
        }

        var entries = authored.Entries.Select(item => item with
        {
            OwnerEvidence = item.OwnerEvidence ?? DeriveLegacyBaselines(before)[item.EntryId],
            SourcePreviewOperationIds = expectedSources.Single(source => source.EntryId == item.EntryId)
                .OperationIds
        }).ToArray();
        var corrected = gain with
        {
            Kind = intent.Method,
            RawInput = command.ResolvedRawInput,
            RollOperationId = intent.Method == "application-roll" ? command.OperationId : null,
            AcceptedBase = command.ResolvedAcceptedBase,
            LastCorrectionOperationId = command.OperationId
        };
        var gains = authored.Gains.Select(item => item.GainId == gain.GainId ? corrected : item).ToArray();
        var candidate = new CharacterComposition(composition.Build, facts with
        {
            AuthoredAdvancement = new(3, entries, gains)
        });
        ValidatePersistedComposition(candidate);
        return candidate;
    }

    private static bool InvalidPreviewInput(AuthoredHitPointPreviewPayload.GainIntent gain, int die, int fixedValue)
    {
        return gain.AttainedLevel is < 2 or > 20 || gain.Method switch
        {
            "fixed" => gain.RawInput != fixedValue,
            "physical-roll" => gain.RawInput is null || gain.RawInput < 1 || gain.RawInput > die,
            "application-roll" => gain.RawInput is not null,
            _ => true
        };
    }

    /// <inheritdoc />
    public ICharacterComposition Apply(ICharacterComposition before, AuthoredLevelCommand command)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(command);
        ValidatePersistedComposition(before);
        var facts = BuildRules.Facts(before);
        var authored = facts.AuthoredAdvancement!;
        var entry = authored.Entries.SingleOrDefault(item => item.Active && item.EntryId == command.EntryId)
            ?? throw new AuthoredEntryUnavailableException();
        RequireAppliedEntry(before, authored, entry);
        if (command.TargetLevel < 1 || command.NewGains is null
            || _pack.Elements[entry.ClassElementId].GetComponent<ProgressionComponent>() is not { } progression
            || command.TargetLevel > progression.Declaration.Maximum)
        {
            throw new ArgumentException("The authored target level is invalid.", nameof(command));
        }
        var starting = authored.Gains.Single(gain => gain.EntryId == entry.EntryId && gain.Kind == "automatic-starting");
        var mechanic = _pack.Elements[starting.ElementId].Property<HitPointGainComponent>()!;
        var required = Enumerable.Range(1, command.TargetLevel)
            .Where(level => authored.Gains.All(gain => gain.EntryId != entry.EntryId || gain.AttainedLevel != level))
            .ToArray();
        if (command.NewGains.Any(gain => gain is null || gain.Kind is not ("fixed" or "physical-roll")
                || gain.RawInput < 1 || gain.RawInput > mechanic.Die
                || gain.Kind == "fixed" && gain.RawInput != mechanic.Fixed)
            || !command.NewGains.Select(gain => gain.AttainedLevel).Order().SequenceEqual(required))
        {
            throw new ArgumentException("The authored gain inputs do not cover the new levels.", nameof(command));
        }
        var entries = authored.Entries.Select(item => item.EntryId == entry.EntryId
            ? item with { Level = command.TargetLevel } : item).ToArray();
        var gains = authored.Gains.Concat(command.NewGains.Select(gain =>
            new AuthoredHitPointGain(Guid.NewGuid(), entry.EntryId, starting.GrantId, starting.ElementId,
                gain.AttainedLevel, gain.Kind, gain.RawInput, null, "pending", null, null))).ToArray();
        var candidate = new CharacterComposition(((CharacterComposition)before).Build,
            facts with { AuthoredAdvancement = new(authored.Version, entries, gains) });
        ValidatePersistedComposition(candidate);
        return candidate;
    }

    /// <inheritdoc />
    ICharacterComposition ICharacterCompositionEdit<AuthoredHitPointPreviewPayload>.Apply(
        ICharacterComposition before, AuthoredHitPointPreviewPayload command)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(command);
        ValidatePersistedComposition(before);
        var facts = BuildRules.Facts(before);
        var authored = facts.AuthoredAdvancement!;
        var entry = authored.Entries.SingleOrDefault(item => item.Active && item.EntryId == command.EntryId);
        if (entry is null || command.Version != 1 || command.OperationId == Guid.Empty
            || command.Content != Content || command.RulesetId != RulesetId
            || command.RawPackSha256 != ExpectedRawPackSha256
            || command.ClassElementId != entry.ClassElementId || command.SelectionId != entry.SelectionId
            || command.Gains is null || command.OriginalIntent is null
            || _pack.Elements[entry.ClassElementId].GetComponent<ProgressionComponent>() is not { } progression
            || command.TargetLevel < 1 || command.TargetLevel > progression.Declaration.Maximum)
        {
            throw new ArgumentException("The authored preview does not match the active entry.", nameof(command));
        }
        RequireAppliedEntry(before, authored, entry);
        var starting = authored.Gains.Single(gain => gain.EntryId == entry.EntryId && gain.Kind == "automatic-starting");
        var mechanic = _pack.Elements[starting.ElementId].Property<HitPointGainComponent>()!;
        var required = Enumerable.Range(1, command.TargetLevel)
            .Where(level => authored.Gains.All(gain => gain.EntryId != entry.EntryId || gain.AttainedLevel != level));
        if (starting.GrantId != command.GrantId || starting.ElementId != command.ElementId
            || command.Gains.Any(gain => gain is null || gain.GainId == Guid.Empty
                || gain.Method is not ("fixed" or "physical-roll" or "application-roll")
                || gain.RawInput < 1 || gain.RawInput > mechanic.Die
                || gain.Method == "fixed" && gain.RawInput != mechanic.Fixed)
            || !command.Gains.Select(gain => gain.AttainedLevel).SequenceEqual(required)
            || command.Gains.Select(gain => gain.GainId).Distinct().Count() != command.Gains.Count
            || command.Gains.Any(gain => authored.Gains.Any(saved => saved.GainId == gain.GainId)))
        {
            throw new ArgumentException("The authored preview gains are invalid.", nameof(command));
        }
        var entries = authored.Entries.Select(item => item.EntryId == entry.EntryId
            ? item with
            {
                Level = command.TargetLevel,
                SourcePreviewOperationIds = authored.Version == 3
                    ? Array.AsReadOnly(item.SourcePreviewOperationIds!.Append(command.OperationId).Distinct().Order().ToArray())
                    : item.SourcePreviewOperationIds
            }
            : item).ToArray();
        var gains = authored.Gains.Concat(command.Gains.Select(gain =>
            new AuthoredHitPointGain(gain.GainId, entry.EntryId, starting.GrantId, starting.ElementId,
                gain.AttainedLevel, gain.Method, gain.RawInput,
                gain.Method == "application-roll" ? command.OperationId : null, "pending", null, null))).ToArray();
        var candidate = new CharacterComposition(((CharacterComposition)before).Build,
            facts with { AuthoredAdvancement = new(authored.Version, entries, gains) });
        _buildRules.Validate(candidate);
        return candidate;
    }

    /// <inheritdoc />
    public void ValidatePersistedComposition(ICharacterComposition composition)
    {
        _ = ValidateCompositionAndGetView(composition);
    }

    private BuildView? ValidateCompositionAndGetView(ICharacterComposition composition)
    {
        ArgumentNullException.ThrowIfNull(composition);
        _buildRules.Validate(composition);
        var facts = BuildRules.Facts(composition);
        var authored = facts.AuthoredAdvancement
            ?? throw new InvalidSavedBuildCompositionException("The authored advancement facts are missing.");
        authored.ValidateStructure();
        if (facts.FeatAbilityDecisions is { } numericDecisions)
        {
            NumericFeatOwnerValidation.Validate(_pack, Content, authored, numericDecisions);
        }
        if (authored.Version >= 2)
        {
            ValidateV2RetainedDeclarations(composition);
            ValidateSelectedMarkers(composition);
            if (facts.Choices.Any(choice => choice.Value.Any(id =>
                    _pack.Elements.TryGetValue(id, out var item) && item.Type == "class"
                    && (choice.Value.Count != 1 || !authored.Entries.Any(entry =>
                        entry.SelectionId == choice.Key && entry.ClassElementId == id)))))
            {
                throw new InvalidSavedBuildCompositionException("A recorded authored class has no retained entry.");
            }
            var live = _buildRules.View(composition);
            if (live.Occurrences.Any(item => item.Element.Type == "class"
                && live.OccurrencePaths.TryGetValue(item.Path, out var key)
                && key.Kind == OccurrenceKind.SelectionAnswer
                && !authored.Entries.Any(entry => entry.Active && entry.ClassElementId == item.Element.Id
                    && live.DecisionOrigins.TryGetValue(entry.SelectionId, out var decision)
                    && key == OccurrenceKey.Answer(decision.Owner, decision.LocalId, entry.ClassElementId))))
            {
                throw new InvalidSavedBuildCompositionException("A live authored class has no selected entry.");
            }
            return live;
        }
        if (facts.Choices.Any(choice => choice.Value.Any(id =>
                _pack.Elements.TryGetValue(id, out var item) && item.Type == "class"
                && !authored.Entries.Any(entry => entry.Active && entry.SelectionId == choice.Key
                    && entry.ClassElementId == id))))
        {
            throw new InvalidSavedBuildCompositionException("A selected authored class has no retained active entry.");
        }
        foreach (var entry in authored.Entries)
        {
            if (!_pack.Elements.TryGetValue(entry.ClassElementId, out var retainedClass)
                || AuthoredHitPointGrantShape.Evaluate(_pack, retainedClass).Grant is null)
            {
                throw new InvalidSavedBuildCompositionException("The retained authored class has an unsupported hit-point Grant shape.");
            }
            var selected = facts.Choices.TryGetValue(entry.SelectionId, out var answers)
                && answers.Contains(entry.ClassElementId, StringComparer.Ordinal);
            if (entry.Active != selected || selected && answers!.Count != 1)
            {
                throw new InvalidSavedBuildCompositionException("The retained class entry does not match its Selection.");
            }

            var choices = facts.Choices.ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal);
            choices[entry.SelectionId] = [entry.ClassElementId];
            var entries = authored.Entries.Select(item => item with { Active = item.EntryId == entry.EntryId }).ToArray();
            var reconstructed = new BuildFacts(choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, facts.WeaponAllocations)
            {
                AuthoredAdvancement = new(authored.Version, entries, authored.Gains),
                FeatAbilityDecisions = facts.FeatAbilityDecisions
            };
            var graph = BuildGraph(reconstructed);
            var matching = graph.Occurrences.Where(item => item.Element.Property<HitPointGainComponent>() is not null
                && HasEntryAncestor(graph.OccurrenceKeys[item.Path], entry.EntryId)).ToArray();
            if (matching.Length != 1
                || AuthoredHitPointBinding.TryCreate(_pack, Content, graph, reconstructed.AuthoredAdvancement!, matching[0].Path)
                    is not { } binding)
            {
                throw new InvalidSavedBuildCompositionException("A retained authored entry lacks its real supported occurrence and Grant.");
            }
            if (entry.Active && !_buildRules.View(composition).OccurrenceKeys.Contains(binding.Origin))
            {
                throw new InvalidSavedBuildCompositionException("The selected authored class occurrence is not active and qualified.");
            }
            ValidateGains(authored, entry, binding);
        }

        var activeGraph = BuildGraph(facts);
        if (activeGraph.Occurrences.Any(item => item.Element.Type == "class" && item.Decision is not null
            && !authored.Entries.Any(entry => entry.Active && entry.SelectionId == item.Decision
                && entry.ClassElementId == item.Element.Id)))
        {
            throw new InvalidSavedBuildCompositionException("The selected authored class has no retained entry.");
        }
        return null;
    }

    /// <inheritdoc />
    public void ValidatePersistedComposition(ICharacterComposition composition, CharacterCompositionValidationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.CharacterId == Guid.Empty || context.OwnerId == Guid.Empty
            || context.RulesetId != RulesetId || context.Content != Content
            || context.RawPackSha256 != ExpectedRawPackSha256 || context.IsMigrationCandidate)
        {
            throw new InvalidSavedBuildCompositionException("The authored validation context does not match the trusted binding.");
        }
        ValidatePersistedComposition(composition);
        if (SupportsWeaponAllocations && context.Acceptance is null && context.Revision == 0
            && BuildRules.Facts(composition).WeaponAllocations is not { Entries.Count: 0 })
        {
            throw new InvalidSavedBuildCompositionException("A new authored build must have no weapon allocations.");
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<Guid> RequiredOperationIds(ICharacterComposition composition)
    {
        ArgumentNullException.ThrowIfNull(composition);
        var advancement = BuildRules.Facts(composition).AuthoredAdvancement
            ?? throw new InvalidSavedBuildCompositionException("The authored advancement facts are missing.");
        advancement.ValidateStructure();
        return advancement.Gains.Where(gain => gain.Kind == "application-roll")
            .Select(gain => gain.RollOperationId!.Value)
            .Concat(advancement.Version == 3
                ? advancement.Entries.SelectMany(entry => entry.SourcePreviewOperationIds!)
                    .Concat(advancement.Gains.Where(gain => gain.LastCorrectionOperationId.HasValue)
                        .Select(gain => gain.LastCorrectionOperationId!.Value))
                : [])
            .Distinct().Order().ToArray();
    }

    /// <inheritdoc />
    public IReadOnlyList<CharacterOperationFingerprintClaim> ValidateOperationEvidence(
        ICharacterComposition composition, CharacterCompositionValidationContext context,
        CharacterOperationEvidenceSet evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        ValidatePersistedComposition(composition, context);
        var ids = RequiredOperationIds(composition);
        if (ids.Count != evidence.Operations.Count)
        {
            throw new InvalidSavedBuildCompositionException("The authored operation evidence set is incomplete.");
        }
        var facts = BuildRules.Facts(composition).AuthoredAdvancement!;
        var claims = new List<CharacterOperationFingerprintClaim>(ids.Count);
        foreach (var id in ids)
        {
            if (!evidence.Operations.TryGetValue(id, out var operation))
            {
                throw new InvalidSavedBuildCompositionException("The authored operation evidence is missing.");
            }
            if (operation.OperationKind == AuthoredHitPointPreviewValidation.OperationKind)
            {
                AuthoredHitPointPreviewPayload payload;
                try
                {
                    payload = AuthoredHitPointPreviewPayload.Deserialize(operation.Payload);
                }
                catch (Exception exception) when (exception is JsonException or ArgumentException)
                {
                    throw new InvalidSavedBuildCompositionException("The authored operation evidence payload is invalid.");
                }
                AuthoredHitPointPreviewValidation.Validate(payload, operation, context, facts, _pack);
                claims.Add(new(id, payload.FingerprintIntent()));
            }
            else if (operation.OperationKind == CorrectionOperationKind)
            {
                AuthoredGainCorrectionPayload payload;
                try
                {
                    payload = AuthoredGainCorrectionPayload.Deserialize(operation.Payload);
                }
                catch (Exception exception) when (exception is JsonException or ArgumentException)
                {
                    throw new InvalidSavedBuildCompositionException("The authored correction evidence payload is invalid.");
                }
                AuthoredGainCorrectionValidation.Validate(payload, operation, context, facts, _pack);
                claims.Add(new(id, payload.FingerprintIntent()));
            }
            else
            {
                throw new InvalidSavedBuildCompositionException("The authored operation evidence kind is invalid.");
            }
        }
        ValidateSourceReceiptMap(facts, evidence);
        return claims.AsReadOnly();
    }

    private static void ValidateSourceReceiptMap(AuthoredAdvancementFacts facts,
        CharacterOperationEvidenceSet evidence)
    {
        var sourceOwners = facts.Version == 3
            ? facts.Entries.SelectMany(entry => entry.SourcePreviewOperationIds!
                    .Select(id => (Id: id, EntryId: entry.EntryId)))
                .ToDictionary(item => item.Id, item => item.EntryId)
            : facts.Gains.Where(gain => gain.Kind == "application-roll")
                .Select(gain => (Id: gain.RollOperationId!.Value, gain.EntryId))
                .GroupBy(item => item.Id)
                .ToDictionary(group => group.Key, group => group.Select(item => item.EntryId).Distinct().Single());
        var mappedGains = new HashSet<Guid>();
        foreach (var (sourceId, entryId) in sourceOwners)
        {
            if (!evidence.Operations.TryGetValue(sourceId, out var operation)
                || operation.OperationKind != AuthoredHitPointPreviewValidation.OperationKind)
            {
                throw new InvalidSavedBuildCompositionException("An authored source ID does not identify a level preview.");
            }
            var payload = DeserializeLevelPreview(operation);
            if (payload.EntryId != entryId)
            {
                throw new InvalidSavedBuildCompositionException("An authored source preview belongs to another retained entry.");
            }
            foreach (var item in payload.Gains)
            {
                if (!mappedGains.Add(item.GainId))
                {
                    throw new InvalidSavedBuildCompositionException("An authored source gain is mapped more than once.");
                }
            }
        }
    }

    /// <inheritdoc />
    public void ValidateOperationTransition(ICharacterComposition before, ICharacterComposition candidate,
        CharacterCompositionValidationContext context, CharacterOperationEvidenceSet evidence)
    {
        ArgumentNullException.ThrowIfNull(before);
        var oldFacts = BuildRules.Facts(before);
        var nextFacts = BuildRules.Facts(candidate);
        var old = oldFacts.AuthoredAdvancement
            ?? throw new InvalidSavedBuildCompositionException("The authored advancement facts are missing.");
        var next = nextFacts.AuthoredAdvancement
            ?? throw new InvalidSavedBuildCompositionException("The authored advancement facts are missing.");
        var correction = ResolveCorrectionAcceptance(context, evidence);
        if (correction is not null)
        {
            ValidateCorrectionTransition(before, candidate, context, evidence, old, next, correction);
        }
        else if (old.Version == 1 && next.Version == 2)
        {
            // The store supplies its own receipt-validated transaction-read before.
            ValidateLegacyCandidateWitnesses(before, candidate);
        }
        else if (old.Version == 2 && next.Version == 2)
        {
            ValidateV2WitnessContinuity(before, candidate);
        }
        else if (old.Version == 3 && next.Version == 3)
        {
            ValidateV2WitnessContinuity(before, candidate);
        }
        else if (old.Version == 1 && next.Version == 1)
        {
            ValidateNewEntryTransition(before, candidate, requireWitness: false);
        }
        else
        {
            throw new InvalidSavedBuildCompositionException("The authored advancement version transition is invalid.");
        }
        ValidateChoiceDelta(before, candidate, oldFacts, nextFacts);
        ValidateOperationEvidence(candidate, context, evidence);
        ValidatePersistedComposition(before, context);
        foreach (var original in old.Entries)
        {
            var current = next.Entries.SingleOrDefault(entry => entry.EntryId == original.EntryId);
            if (current is null || current.ClassElementId != original.ClassElementId
                || current.SelectionId != original.SelectionId
                || old.Version == 1 && next.Version == 1
                    && !LegacyOwner(oldFacts, old, original).SamePath(LegacyOwner(nextFacts, next, current)))
            {
                throw new InvalidSavedBuildCompositionException("An existing authored entry changed its validated owner.");
            }
        }
        foreach (var original in old.Gains)
        {
            var current = next.Gains.SingleOrDefault(gain => gain.GainId == original.GainId);
            if (current is null
                || original.EntryId != current.EntryId || original.GrantId != current.GrantId
                || original.ElementId != current.ElementId || original.AttainedLevel != current.AttainedLevel
                || original.State == "accepted" && original != current
                    && (correction is null || correction.OriginalIntent.GainId != original.GainId
                        || !IsExpectedCorrectedGain(current, correction))
                || original.State == "pending"
                    && (correction is null || correction.OriginalIntent.GainId != original.GainId)
                    && (original.Kind != current.Kind
                    || original.RawInput != current.RawInput
                    || original.RollOperationId != current.RollOperationId
                    || original.LastCorrectionOperationId != current.LastCorrectionOperationId)
                || original.State == "pending" && current.State == "accepted"
                    && !HasRealGainModifier(candidate, next, current))
            {
                throw new InvalidSavedBuildCompositionException("An existing authored gain was altered or removed.");
            }
        }
        foreach (var gain in next.Gains.Where(gain => old.Gains.All(previous => previous.GainId != gain.GainId)))
        {
            if (gain.State == "accepted" && !HasRealGainModifier(candidate, next, gain)
                || gain.Kind == "application-roll"
                    && (evidence.Phase != CharacterOperationEvidencePhase.ConfirmCandidate
                        || context.Acceptance?.OperationId != gain.RollOperationId))
            {
                throw new InvalidSavedBuildCompositionException("A new authored gain lacks its real modifier or matching preview.");
            }
        }
        ValidateSourceSetTransition(before, candidate, context, evidence, old, next, correction);
        ValidateLevelAndGainTransition(before, candidate, old, next);
    }

    private AuthoredGainCorrectionPayload? ResolveCorrectionAcceptance(
        CharacterCompositionValidationContext context, CharacterOperationEvidenceSet evidence)
    {
        if (evidence.Phase != CharacterOperationEvidencePhase.ConfirmCandidate
            || context.Acceptance is null
            || !evidence.Operations.TryGetValue(context.Acceptance.OperationId, out var operation)
            || operation.OperationKind != CorrectionOperationKind)
        {
            return null;
        }
        try
        {
            return AuthoredGainCorrectionPayload.Deserialize(operation.Payload);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            throw new InvalidSavedBuildCompositionException("The accepted authored correction payload is invalid.");
        }
    }

    private void ValidateCorrectionTransition(ICharacterComposition before, ICharacterComposition candidate,
        CharacterCompositionValidationContext context, CharacterOperationEvidenceSet evidence,
        AuthoredAdvancementFacts old, AuthoredAdvancementFacts next,
        AuthoredGainCorrectionPayload correction)
    {
        if (context.Acceptance?.OperationId != correction.OperationId
            || correction.OriginalIntent.OperationId != correction.OperationId
            || old.Version is not (1 or 2 or 3) || next.Version != 3
            || old.Entries.Count != next.Entries.Count || old.Gains.Count != next.Gains.Count)
        {
            throw new InvalidSavedBuildCompositionException("The authored correction version transition is invalid.");
        }
        ValidatePersistedComposition(before, context);
        var expectedSources = DeriveSourceSets(old);
        if (!SourceSetsEqual(correction.SourcePreviewSets, expectedSources)
            || !SourceSetsEqual(ToSourceSets(next), expectedSources))
        {
            throw new InvalidSavedBuildCompositionException("The authored correction source receipts changed.");
        }
        if (old.Version == 1)
        {
            var trustedEnvelope = CreateLegacyEnvelope(before);
            ValidateLegacyEnvelope(before, trustedEnvelope);
            var baselines = DeriveLegacyBaselines(before);
            foreach (var entry in next.Entries)
            {
                var baseline = baselines[entry.EntryId];
                if (entry.OwnerEvidence is not { Kind: "legacy-validation-baseline" } witness
                    || !witness.Path.SamePath(baseline.Path) || witness.GrantId != baseline.GrantId
                    || witness.GrantTargetElementId != baseline.GrantTargetElementId)
                {
                    throw new InvalidSavedBuildCompositionException("The v1 authored correction did not derive its trusted baseline.");
                }
            }
        }
        else
        {
            foreach (var entry in old.Entries)
            {
                var current = next.Entries.SingleOrDefault(item => item.EntryId == entry.EntryId);
                if (current is null || current.OwnerEvidence is null || entry.OwnerEvidence is null
                    || current.OwnerEvidence.Kind != entry.OwnerEvidence.Kind
                    || !current.OwnerEvidence.Path.SamePath(entry.OwnerEvidence.Path)
                    || current.OwnerEvidence.GrantId != entry.OwnerEvidence.GrantId
                    || current.OwnerEvidence.GrantTargetElementId != entry.OwnerEvidence.GrantTargetElementId)
                {
                    throw new InvalidSavedBuildCompositionException("The authored correction changed a retained owner.");
                }
            }
        }

        foreach (var entry in old.Entries)
        {
            var current = next.Entries.Single(item => item.EntryId == entry.EntryId);
            if (entry.ClassElementId != current.ClassElementId || entry.SelectionId != current.SelectionId
                || entry.Level != current.Level || entry.Active != current.Active)
            {
                throw new InvalidSavedBuildCompositionException("The authored correction changed a retained entry.");
            }
        }
        var changed = old.Gains.Where(gain =>
            next.Gains.Single(item => item.GainId == gain.GainId) != gain).ToArray();
        if (changed.Length != 1 || changed[0] != correction.Before
            || changed[0].GainId != correction.OriginalIntent.GainId
            || !IsExpectedCorrectedGain(next.Gains.Single(item => item.GainId == changed[0].GainId), correction)
            || before is not CharacterComposition oldComposition || candidate is not CharacterComposition nextComposition
            || JsonSerializer.Serialize(new CharacterComposition(oldComposition.Build,
                FactsWithoutAuthored(BuildRules.Facts(before))))
                != JsonSerializer.Serialize(new CharacterComposition(nextComposition.Build,
                    FactsWithoutAuthored(BuildRules.Facts(candidate)))))
        {
            throw new InvalidSavedBuildCompositionException("The authored correction changed unrelated Character facts.");
        }

        var sourceIds = expectedSources.SelectMany(set => set.OperationIds).Distinct().ToArray();
        foreach (var id in sourceIds)
        {
            if (!evidence.Operations.TryGetValue(id, out var source))
            {
                throw new InvalidSavedBuildCompositionException("An original authored source preview is missing.");
            }
            var payload = DeserializeLevelPreview(source);
            AuthoredHitPointPreviewValidation.Validate(payload, source, context, old, _pack);
        }
    }

    private static BuildFacts FactsWithoutAuthored(BuildFacts facts)
    {
        return facts with { AuthoredAdvancement = null };
    }

    private static bool IsExpectedCorrectedGain(AuthoredHitPointGain gain,
        AuthoredGainCorrectionPayload correction)
    {
        return gain.GainId == correction.Before.GainId
            && gain.EntryId == correction.Before.EntryId
            && gain.GrantId == correction.Before.GrantId
            && gain.ElementId == correction.Before.ElementId
            && gain.AttainedLevel == correction.Before.AttainedLevel
            && (correction.Version == 1 ? gain.State == "accepted" : gain.State is "pending" or "accepted")
            && gain.Kind == correction.ResolvedMethod
            && gain.RawInput == correction.ResolvedRawInput
            && gain.RollOperationId == (correction.ResolvedMethod == "application-roll"
                ? correction.OperationId : null)
            && (correction.Version == 1
                ? gain.ModifierAtGain == correction.Before.ModifierAtGain
                    && gain.AcceptedBase == correction.ResolvedAcceptedBase
                : gain.State == "pending"
                    ? gain.ModifierAtGain is null && gain.AcceptedBase is null
                    : gain.ModifierAtGain is not null && gain.AcceptedBase is not null)
            && gain.LastCorrectionOperationId == correction.OperationId;
    }

    private void ValidateSourceSetTransition(ICharacterComposition before, ICharacterComposition candidate,
        CharacterCompositionValidationContext context, CharacterOperationEvidenceSet evidence,
        AuthoredAdvancementFacts old, AuthoredAdvancementFacts next,
        AuthoredGainCorrectionPayload? correction)
    {
        if (next.Version != 3)
        {
            return;
        }
        var oldSets = old.Version == 3 ? ToSourceSets(old) : DeriveSourceSets(old);
        var nextSets = ToSourceSets(next);
        if (correction is not null)
        {
            if (!SourceSetsEqual(nextSets, oldSets))
            {
                throw new InvalidSavedBuildCompositionException("A correction altered an original source-preview set.");
            }
            return;
        }
        var confirmedLevelPreview = evidence.Phase == CharacterOperationEvidencePhase.ConfirmCandidate
            && context.Acceptance is not null
            && evidence.Operations.TryGetValue(context.Acceptance.OperationId, out var operation)
            && operation.OperationKind == AuthoredHitPointPreviewValidation.OperationKind;
        foreach (var oldSet in oldSets)
        {
            var nextSet = nextSets.SingleOrDefault(set => set.EntryId == oldSet.EntryId);
            if (nextSet is null)
            {
                throw new InvalidSavedBuildCompositionException("An authored source-preview set was removed.");
            }
            var expected = oldSet.OperationIds.ToList();
            if (confirmedLevelPreview && next.Gains.Any(gain => gain.EntryId == oldSet.EntryId
                    && old.Gains.All(item => item.GainId != gain.GainId)))
            {
                expected.Add(context.Acceptance!.OperationId);
                expected = expected.Distinct().Order().ToList();
            }
            if (!nextSet.OperationIds.SequenceEqual(expected))
            {
                throw new InvalidSavedBuildCompositionException("An authored source-preview set changed without its matching level preview.");
            }
        }
        var oldEntryIds = oldSets.Select(set => set.EntryId).ToHashSet();
        if (nextSets.Where(set => !oldEntryIds.Contains(set.EntryId))
            .Any(set => set.OperationIds.Count != 0))
        {
            throw new InvalidSavedBuildCompositionException("A new authored entry cannot claim an earlier source preview.");
        }
    }

    private static AuthoredHitPointPreviewPayload DeserializeLevelPreview(CharacterOperationEvidence operation)
    {
        try
        {
            return AuthoredHitPointPreviewPayload.Deserialize(operation.Payload);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            throw new InvalidSavedBuildCompositionException("An authored source-preview payload is invalid.");
        }
    }

    private static void ValidateChoiceDelta(ICharacterComposition before, ICharacterComposition candidate,
        BuildFacts oldFacts, BuildFacts nextFacts)
    {
        var changed = oldFacts.Choices.Keys.Union(nextFacts.Choices.Keys, StringComparer.Ordinal)
            .Count(key => !(oldFacts.Choices.GetValueOrDefault(key) ?? [])
                .SequenceEqual(nextFacts.Choices.GetValueOrDefault(key) ?? [], StringComparer.Ordinal));
        if (changed > 1 || changed == 1
            && SerializeWithoutChoices((CharacterComposition)before, oldFacts)
                != SerializeWithoutChoices((CharacterComposition)candidate, nextFacts))
        {
            throw new InvalidSavedBuildCompositionException("A Choice cannot be combined with another composition edit.");
        }
        var inputsChanged = oldFacts.Inputs.Count != nextFacts.Inputs.Count
            || oldFacts.Inputs.Any(pair => !nextFacts.Inputs.TryGetValue(pair.Key, out var value) || value != pair.Value);
        var optionsChanged = oldFacts.OptionOverrides.Count != nextFacts.OptionOverrides.Count
            || oldFacts.OptionOverrides.Any(pair =>
                !nextFacts.OptionOverrides.TryGetValue(pair.Key, out var value) || value != pair.Value);
        var sourcesChanged = (oldFacts.SourceIds is null) != (nextFacts.SourceIds is null)
            || !(oldFacts.SourceIds ?? []).Order(StringComparer.Ordinal)
                .SequenceEqual((nextFacts.SourceIds ?? []).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        if (inputsChanged && (optionsChanged || sourcesChanged))
        {
            throw new InvalidSavedBuildCompositionException("Ability inputs cannot be combined with an option or Source edit.");
        }
    }

    private void ValidateLevelAndGainTransition(ICharacterComposition before, ICharacterComposition candidate,
        AuthoredAdvancementFacts old, AuthoredAdvancementFacts next)
    {
        var changed = old.Entries.Where(entry =>
            next.Entries.Single(item => item.EntryId == entry.EntryId).Level != entry.Level).ToArray();
        var addedForRetained = next.Gains.Where(gain => old.Entries.Any(entry => entry.EntryId == gain.EntryId)
            && old.Gains.All(previous => previous.GainId != gain.GainId)).ToArray();
        if (changed.Length == 0 && addedForRetained.Length == 0)
        {
            return;
        }
        if (changed.Length != 1 || !changed[0].Active
            || next.Entries.Single(item => item.EntryId == changed[0].EntryId) is not { Active: true } current
            || !HasAppliedEntry(before, old, changed[0]) || !HasAppliedEntry(candidate, next, current)
            || JsonSerializer.Serialize(new CharacterComposition(((CharacterComposition)before).Build,
                BuildRules.Facts(before) with { AuthoredAdvancement = null }))
                != JsonSerializer.Serialize(new CharacterComposition(((CharacterComposition)candidate).Build,
                    BuildRules.Facts(candidate) with { AuthoredAdvancement = null }))
            || next.Entries.Count != old.Entries.Count
            || next.Entries.Where(entry => entry.EntryId != current.EntryId)
                .Any(entry => old.Entries.SingleOrDefault(item => item.EntryId == entry.EntryId) is not { } previous
                    || entry.Level != previous.Level || entry.Active != previous.Active)
            || addedForRetained.Any(gain => gain.EntryId != current.EntryId
                || gain.Kind is not ("fixed" or "physical-roll" or "application-roll"))
            || !addedForRetained.Select(gain => gain.AttainedLevel).Order().SequenceEqual(
                Enumerable.Range(1, current.Level).Where(level =>
                    old.Gains.All(gain => gain.EntryId != current.EntryId || gain.AttainedLevel != level))))
        {
            throw new InvalidSavedBuildCompositionException("The authored level and gain transition is invalid.");
        }
    }

    private AuthoredOwnerPath LegacyOwner(BuildFacts facts, AuthoredAdvancementFacts authored, AuthoredClassEntry entry)
    {
        var choices = facts.Choices.ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal);
        choices[entry.SelectionId] = [entry.ClassElementId];
        var entries = authored.Entries.Select(item => item with { Active = item.EntryId == entry.EntryId }).ToArray();
        var reconstructed = new BuildFacts(choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, facts.WeaponAllocations)
        {
            AuthoredAdvancement = new(authored.Version, entries, authored.Gains),
            FeatAbilityDecisions = facts.FeatAbilityDecisions
        };
        try
        {
            return BuildGraph(reconstructed).CaptureOwner(entry.SelectionId, Content.CharacterElementId);
        }
        catch (InvalidOperationException)
        {
            throw new InvalidSavedBuildCompositionException("The retained authored owner cannot be established.");
        }
    }

    // Preparation only: the store must independently repeat this derivation
    // from its transaction-read, receipt-validated before state.
    internal IReadOnlyDictionary<Guid, AuthoredOwnerEvidence> DeriveLegacyBaselines(ICharacterComposition before)
    {
        ValidatePersistedComposition(before);
        var facts = BuildRules.Facts(before);
        var authored = facts.AuthoredAdvancement!;
        var result = new Dictionary<Guid, AuthoredOwnerEvidence>();
        foreach (var entry in authored.Entries)
        {
            var starting = authored.Gains.Single(gain => gain.EntryId == entry.EntryId
                && gain.Kind == "automatic-starting");
            var baseline = AuthoredOwnerEvidence.LegacyBaseline(LegacyOwner(facts, authored, entry),
                starting.GrantId, starting.ElementId);
            baseline.ValidateDeclarations(_pack, Content, entry.ClassElementId);
            result.Add(entry.EntryId, baseline);
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, AuthoredOwnerEvidence>(result);
    }

    private static IReadOnlyList<AuthoredGainCorrectionPayload.EntrySourceSet> DeriveSourceSets(
        AuthoredAdvancementFacts authored)
    {
        if (authored.Version == 3)
        {
            return ToSourceSets(authored);
        }
        return Array.AsReadOnly(authored.Entries.OrderBy(entry => entry.EntryId).Select(entry =>
            new AuthoredGainCorrectionPayload.EntrySourceSet(entry.EntryId, Array.AsReadOnly(authored.Gains
                .Where(gain => gain.EntryId == entry.EntryId && gain.Kind == "application-roll")
                .Select(gain => gain.RollOperationId!.Value).Distinct().Order().ToArray()))).ToArray());
    }

    private static IReadOnlyList<AuthoredGainCorrectionPayload.EntrySourceSet> ToSourceSets(
        AuthoredAdvancementFacts authored)
    {
        return Array.AsReadOnly(authored.Entries.OrderBy(entry => entry.EntryId).Select(entry =>
            new AuthoredGainCorrectionPayload.EntrySourceSet(entry.EntryId,
                Array.AsReadOnly(entry.SourcePreviewOperationIds!.ToArray()))).ToArray());
    }

    private static bool SourceSetsEqual(
        IReadOnlyList<AuthoredGainCorrectionPayload.EntrySourceSet>? actual,
        IReadOnlyList<AuthoredGainCorrectionPayload.EntrySourceSet> expected)
    {
        return actual is not null && actual.Count == expected.Count
            && actual.Select(set => set.EntryId).SequenceEqual(expected.Select(set => set.EntryId))
            && actual.Zip(expected).All(pair => pair.First.OperationIds is not null
                && pair.First.OperationIds.SequenceEqual(pair.Second.OperationIds));
    }

    // Produces only a non-persistable intermediate. A transaction must derive
    // it from its independently receipt-validated authoritative before state.
    internal CharacterComposition CreateLegacyEnvelope(ICharacterComposition before)
    {
        var baselines = DeriveLegacyBaselines(before);
        var composition = (CharacterComposition)before;
        var facts = BuildRules.Facts(before);
        var authored = facts.AuthoredAdvancement!;
        var entries = authored.Entries.Select(entry => entry with { OwnerEvidence = baselines[entry.EntryId] })
            .ToArray();
        return new CharacterComposition(composition.Build, facts with
        {
            AuthoredAdvancement = new(2, entries, authored.Gains)
        });
    }

    // Checks an unedited intermediate envelope. The transaction must invoke
    // this against its own validated before state and then validate the final edit.
    internal void ValidateLegacyEnvelope(ICharacterComposition before, ICharacterComposition envelope)
    {
        var baselines = DeriveLegacyBaselines(before);
        var oldFacts = BuildRules.Facts(before);
        var nextFacts = BuildRules.Facts(envelope);
        var old = oldFacts.AuthoredAdvancement!;
        var next = nextFacts.AuthoredAdvancement
            ?? throw new InvalidSavedBuildCompositionException("The legacy conversion is incomplete.");
        next.ValidateV2Structure();
        if (before is not CharacterComposition oldComposition || envelope is not CharacterComposition nextComposition
            || JsonSerializer.Serialize(new CharacterComposition(oldComposition.Build,
                oldFacts with { AuthoredAdvancement = null }))
                != JsonSerializer.Serialize(new CharacterComposition(nextComposition.Build,
                    nextFacts with { AuthoredAdvancement = null }))
            || old.Entries.Count != next.Entries.Count || old.Gains.Count != next.Gains.Count
            || old.Gains.Any(gain => !next.Gains.Contains(gain)))
        {
            throw new InvalidSavedBuildCompositionException("The legacy conversion does not preserve the complete ledger.");
        }
        foreach (var original in old.Entries)
        {
            var current = next.Entries.SingleOrDefault(entry => entry.EntryId == original.EntryId);
            var baseline = baselines[original.EntryId];
            if (current is null || current.ClassElementId != original.ClassElementId
                || current.SelectionId != original.SelectionId || current.Level != original.Level
                || current.Active != original.Active
                || current.OwnerEvidence is not { Kind: "legacy-validation-baseline" } evidence
                || !evidence.Path.SamePath(baseline.Path) || evidence.GrantId != baseline.GrantId
                || evidence.GrantTargetElementId != baseline.GrantTargetElementId)
            {
                throw new InvalidSavedBuildCompositionException("The legacy conversion changed a retained owner or entry.");
            }
        }
    }

    // Checks only the old-entry witnesses against the transaction before
    // state, not final gains, added entries, qualification or receipt evidence.
    // The full transition validator must also enforce those boundaries.
    internal void ValidateLegacyCandidateWitnesses(ICharacterComposition before, ICharacterComposition candidate)
    {
        ValidatePersistedComposition(before);
        var oldComposition = (CharacterComposition)before;
        var oldFacts = BuildRules.Facts(before);
        var old = oldFacts.AuthoredAdvancement!;
        var next = BuildRules.Facts(candidate).AuthoredAdvancement
            ?? throw new InvalidSavedBuildCompositionException("The legacy conversion is incomplete.");
        ValidateV2RetainedDeclarations(candidate);
        var entries = new List<AuthoredClassEntry>(old.Entries.Count);
        foreach (var original in old.Entries)
        {
            var current = next.Entries.SingleOrDefault(entry => entry.EntryId == original.EntryId);
            if (current is null || current.ClassElementId != original.ClassElementId
                || current.SelectionId != original.SelectionId)
            {
                throw new InvalidSavedBuildCompositionException("The legacy conversion changed a retained owner or entry.");
            }
            entries.Add(original with { OwnerEvidence = current.OwnerEvidence });
        }
        var envelope = new CharacterComposition(oldComposition.Build, oldFacts with
        {
            AuthoredAdvancement = new(2, entries, old.Gains)
        });
        ValidateLegacyEnvelope(before, envelope);
        ValidateV2WitnessContinuity(envelope, candidate);
    }

    // Checks retained declarations without applying their owners or Grants.
    // Transaction evidence and the recomputed selected marker are separate.
    internal void ValidateV2RetainedDeclarations(ICharacterComposition composition)
    {
        var authored = BuildRules.Facts(composition).AuthoredAdvancement
            ?? throw new InvalidSavedBuildCompositionException("The authored advancement facts are missing.");
        authored.ValidateStructure();
        if (authored.Version < 2)
        {
            throw new InvalidSavedBuildCompositionException("The retained authored owner evidence is missing.");
        }
        foreach (var entry in authored.Entries)
        {
            entry.OwnerEvidence!.ValidateDeclarations(_pack, Content, entry.ClassElementId);
            if (!_pack.Elements.TryGetValue(entry.ClassElementId, out var classElement)
                || classElement.GetComponent<ProgressionComponent>()?.Declaration is not { } progression
                || AuthoredHitPointGrantShape.Evaluate(_pack, classElement).Grant is not { } grant
                || !_pack.Elements.TryGetValue(grant.Target!, out var target)
                || target.Property<HitPointGainComponent>() is not { } mechanic)
            {
                throw new InvalidSavedBuildCompositionException("The retained authored class has an unsupported declaration.");
            }
            ValidateGains(authored, entry, progression, mechanic, grant.Id, target.Id);
        }
    }

    // Checks witness continuity and qualified new entries. Full gain and
    // receipt validation are enforced by the surrounding transaction.
    internal void ValidateV2WitnessContinuity(ICharacterComposition before, ICharacterComposition candidate)
    {
        ValidateV2RetainedDeclarations(before);
        ValidateV2RetainedDeclarations(candidate);
        ValidateSelectedMarkers(before);
        ValidateSelectedMarkers(candidate);
        var old = BuildRules.Facts(before).AuthoredAdvancement!;
        var next = BuildRules.Facts(candidate).AuthoredAdvancement!;
        foreach (var original in old.Entries)
        {
            var current = next.Entries.SingleOrDefault(entry => entry.EntryId == original.EntryId);
            var witness = original.OwnerEvidence!;
            var nextWitness = current?.OwnerEvidence;
            if (current is null || current.ClassElementId != original.ClassElementId
                || current.SelectionId != original.SelectionId || nextWitness is null
                || witness.Kind != nextWitness.Kind || !witness.Path.SamePath(nextWitness.Path)
                || witness.GrantId != nextWitness.GrantId || witness.GrantTargetElementId != nextWitness.GrantTargetElementId)
            {
                throw new InvalidSavedBuildCompositionException("Retained authored owner evidence changed.");
            }
        }
        ValidateNewEntryTransition(before, candidate, requireWitness: true);
    }

    private void ValidateNewEntryTransition(ICharacterComposition before, ICharacterComposition candidate,
        bool requireWitness)
    {
        var old = BuildRules.Facts(before).AuthoredAdvancement!;
        var next = BuildRules.Facts(candidate).AuthoredAdvancement!;
        var added = next.Entries.Where(entry => old.Entries.All(previous => previous.EntryId != entry.EntryId)).ToArray();
        if (added.Length == 0)
        {
            return;
        }
        if (added.Length != 1 || added[0] is not { Active: true, Level: 1 }
            || requireWitness && added[0].OwnerEvidence is not { Kind: "captured-selection" }
            || !requireWitness && added[0].OwnerEvidence is not null
            || next.Version == 3 && added[0].SourcePreviewOperationIds is not { Count: 0 })
        {
            throw new InvalidSavedBuildCompositionException("A new authored entry requires an authorized class Choice.");
        }
        var created = added[0];
        var oldFacts = BuildRules.Facts(before);
        var nextFacts = BuildRules.Facts(candidate);
        var oldAnswers = oldFacts.Choices.GetValueOrDefault(created.SelectionId) ?? [];
        var newAnswers = nextFacts.Choices.GetValueOrDefault(created.SelectionId) ?? [];
        if (oldAnswers.Contains(created.ClassElementId, StringComparer.Ordinal)
            || newAnswers.Count != 1 || newAnswers[0] != created.ClassElementId
            || oldFacts.Choices.Where(pair => pair.Key != created.SelectionId).Any(pair =>
                !nextFacts.Choices.TryGetValue(pair.Key, out var answers)
                || !pair.Value.SequenceEqual(answers, StringComparer.Ordinal))
            || nextFacts.Choices.Keys.Any(key => key != created.SelectionId && !oldFacts.Choices.ContainsKey(key))
            || SerializeWithoutChoices((CharacterComposition)before, oldFacts)
                != SerializeWithoutChoices((CharacterComposition)candidate, nextFacts)
            || next.Gains.Count != old.Gains.Count + 1
            || old.Gains.Any(gain => !next.Gains.Contains(gain))
            || next.Gains.Count(gain => gain.EntryId == created.EntryId) != 1
            || old.Entries.Any(entry => next.Entries.SingleOrDefault(item => item.EntryId == entry.EntryId)
                is not { } current || current.Level != entry.Level))
        {
            throw new InvalidSavedBuildCompositionException("A new authored owner requires one authorized class Choice.");
        }
        var view = _buildRules.View(candidate);
        if (!view.DecisionOrigins.TryGetValue(created.SelectionId, out var decision)
            || requireWitness && !view.CaptureOwner(created.SelectionId, Content.CharacterElementId)
                .SamePath(created.OwnerEvidence!.Path)
            || view.Selections.SingleOrDefault(selection => selection.Id == created.SelectionId) is not { } selection
            || !selection.AnswerStatuses.Any(answer => answer.AnswerId == created.ClassElementId
                && answer.State == AnswerState.Active))
        {
            throw new InvalidSavedBuildCompositionException("A new authored owner lacks its qualified selection.");
        }
        var owner = OccurrenceKey.Answer(decision.Owner, decision.LocalId, created.ClassElementId);
        var anchor = OccurrenceKey.Entry(owner, created.EntryId.ToString("D"));
        var gain = next.Gains.Single(item => item.EntryId == created.EntryId);
        var grant = OccurrenceKey.Grant(anchor, gain.GrantId, gain.ElementId);
        if (!view.OccurrenceKeys.Contains(owner) || !view.OccurrenceKeys.Contains(anchor)
            || !view.OccurrenceKeys.Contains(grant))
        {
            throw new InvalidSavedBuildCompositionException("A new authored owner lacks its qualified class and Grant.");
        }
    }

    private static string SerializeWithoutChoices(CharacterComposition composition, BuildFacts facts)
    {
        return JsonSerializer.Serialize(new CharacterComposition(composition.Build,
            new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(), facts.Inputs, facts.Receipts,
                facts.ArmorId, facts.WeaponId, facts.AbilityGeneration, facts.OptionOverrides,
                facts.SourceIds?.Order(StringComparer.Ordinal).ToArray(), facts.WeaponAllocations)
            {
                FeatAbilityDecisions = facts.FeatAbilityDecisions
            }));
    }

    private void ValidateSelectedMarkers(ICharacterComposition composition)
    {
        var stored = BuildRules.Facts(composition).AuthoredAdvancement!;
        var recomputed = ReconcileSelectedSlots(composition);
        if (stored.Entries.Any(entry => entry.Active != recomputed.Entries.Single(
            item => item.EntryId == entry.EntryId).Active))
        {
            throw new InvalidSavedBuildCompositionException("The selected authored class marker is invalid.");
        }
    }

    // Computes only the marker. Declaration, transaction and gain validation
    // remain separate; this is not authority to persist the returned ledger.
    internal AuthoredAdvancementFacts ReconcileSelectedSlots(ICharacterComposition candidate)
    {
        var composition = (CharacterComposition)candidate;
        var facts = BuildRules.Facts(candidate);
        var authored = facts.AuthoredAdvancement
            ?? throw new InvalidSavedBuildCompositionException("The authored advancement facts are missing.");
        authored.ValidateStructure();
        var independentChoices = facts.Choices
            .Select(pair => new KeyValuePair<string, IReadOnlyList<string>>(pair.Key,
                Array.AsReadOnly(pair.Value.Where(id =>
                    !_pack.Elements.TryGetValue(id, out var item) || item.Type != "class").ToArray())))
            .Where(pair => pair.Value.Count > 0)
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var discoveryFacts = new BuildFacts(independentChoices, facts.Inputs, facts.Receipts,
            facts.ArmorId, facts.WeaponId, facts.AbilityGeneration, facts.OptionOverrides,
            facts.SourceIds, facts.WeaponAllocations)
        {
            AuthoredAdvancement = new(authored.Version, authored.Entries.Select(entry => entry with { Active = false }).ToArray(),
                authored.Gains),
            FeatAbilityDecisions = facts.FeatAbilityDecisions
        };
        var view = _buildRules.View(new CharacterComposition(composition.Build, discoveryFacts));
        var selected = authored.Entries.Where(entry =>
            facts.Choices.TryGetValue(entry.SelectionId, out var answers)
            && answers.Count == 1 && answers[0] == entry.ClassElementId
            && view.Selections.Any(selection => selection.Id == entry.SelectionId)
            && view.DecisionOrigins.ContainsKey(entry.SelectionId)
            && authored.AllowsClassOwner(entry.SelectionId,
                view.CaptureOwner(entry.SelectionId, Content.CharacterElementId))).ToArray();
        if (selected.Length > 1)
        {
            throw new InvalidSavedBuildCompositionException("More than one retained class decision is currently selected.");
        }
        return new(authored.Version, authored.Entries.Select(entry => entry with
        {
            Active = selected.Length == 1 && selected[0].EntryId == entry.EntryId
        }).ToArray(), authored.Gains);
    }

    internal bool HasRealGainModifier(ICharacterComposition candidate, AuthoredAdvancementFacts facts,
        AuthoredHitPointGain gain)
    {
        var entry = facts.Entries.SingleOrDefault(item => item.EntryId == gain.EntryId && item.Active);
        if (entry is null || gain.AttainedLevel > entry.Level
            || _pack.Elements[gain.ElementId].Property<HitPointGainComponent>() is not { } mechanic
            || !HasAppliedEntry(candidate, facts, entry))
        {
            return false;
        }
        var view = _buildRules.View(candidate);
        var abilityId = mechanic.Modifier[..^".modifier".Length];
        var ability = view.Abilities.SingleOrDefault(item => item.Id == abilityId);
        return ability is { IsFallback: false, Input: not null, Modifier: not null }
            && ability.Modifier == gain.ModifierAtGain;
    }

    private bool HasAppliedEntry(ICharacterComposition composition, AuthoredAdvancementFacts facts,
        AuthoredClassEntry entry)
    {
        var gain = facts.Gains.Single(item => item.EntryId == entry.EntryId && item.Kind == "automatic-starting");
        var view = _buildRules.View(composition);
        if (!view.DecisionOrigins.TryGetValue(entry.SelectionId, out var decision))
        {
            return false;
        }
        var owner = OccurrenceKey.Answer(decision.Owner, decision.LocalId, entry.ClassElementId);
        var anchor = OccurrenceKey.Entry(owner, entry.EntryId.ToString("D"));
        var origin = OccurrenceKey.Grant(anchor, gain.GrantId, gain.ElementId);
        return view.OccurrenceKeys.Contains(owner) && view.OccurrenceKeys.Contains(anchor)
            && view.OccurrenceKeys.Contains(origin);
    }

    private void RequireAppliedEntry(ICharacterComposition composition, AuthoredAdvancementFacts facts,
        AuthoredClassEntry entry)
    {
        if (!HasAppliedEntry(composition, facts, entry))
        {
            throw new AuthoredEntryUnavailableException();
        }
    }

    private static bool HasEntryAncestor(OccurrenceKey occurrence, Guid entryId)
    {
        for (var current = occurrence; current is not null; current = current.Parent)
        {
            if (current.Kind == OccurrenceKind.Entry && current.First == entryId.ToString("D"))
            {
                return true;
            }
        }
        return false;
    }

    /// <inheritdoc />
    public ICharacterComposition Reconcile(ICharacterComposition before, ICharacterComposition candidate,
        CompositionEditContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ValidatePersistedComposition(before);
        var oldFacts = BuildRules.Facts(before);
        var newFacts = BuildRules.Facts(candidate);
        var weaponChanged = JsonSerializer.Serialize(oldFacts.WeaponAllocations)
            != JsonSerializer.Serialize(newFacts.WeaponAllocations);
        if (weaponChanged && (context.Kind != CompositionEditKind.CapabilityEdit
                || !IsSafeWeaponTransition(before, candidate)))
        {
            throw new InvalidOperationException("The weapon allocation transition is invalid.");
        }
        var oldAdvancement = oldFacts.AuthoredAdvancement!;
        var newAdvancement = newFacts.AuthoredAdvancement
            ?? throw new InvalidSavedBuildCompositionException("The authored advancement facts are missing.");
        newAdvancement.ValidateStructure();
        var numericChanged = SerializeNumericDecisions(oldFacts.FeatAbilityDecisions)
            != SerializeNumericDecisions(newFacts.FeatAbilityDecisions);
        if (numericChanged && (context.Kind != CompositionEditKind.CapabilityEdit
                || !IsSafeNumericTransition(before, candidate)))
        {
            throw new InvalidOperationException("The numeric feat decision transition is invalid.");
        }
        var correctionTarget = context.Kind == CompositionEditKind.CapabilityEdit
            && IsSafeCorrectionTransition(before, candidate, context.Acceptance)
            ? oldAdvancement.Gains.Single(gain =>
                newAdvancement.Gains.Single(item => item.GainId == gain.GainId) != gain).GainId
            : (Guid?)null;
        if (oldAdvancement.Version != newAdvancement.Version
                && !IsSafeCorrectionTransition(before, candidate, context.Acceptance)
            || context.Kind != CompositionEditKind.CapabilityEdit
                && (!oldAdvancement.Entries.SequenceEqual(newAdvancement.Entries)
                    || !oldAdvancement.Gains.SequenceEqual(newAdvancement.Gains))
            || context.Kind == CompositionEditKind.CapabilityEdit && !numericChanged && !weaponChanged
                && !IsSafeLevelTransition(oldAdvancement, newAdvancement, context.Acceptance)
                && !IsSafeCorrectionTransition(before, candidate, context.Acceptance))
        {
            throw new InvalidOperationException("An ordinary edit cannot replace authored advancement facts.");
        }
        if (context.Kind == CompositionEditKind.Choice)
        {
            if (string.IsNullOrWhiteSpace(context.SelectionId))
            {
                throw new InvalidOperationException("The choice edit requires its actual Selection identity.");
            }
            var selectionId = context.SelectionId;
            var answerIds = newFacts.Choices.GetValueOrDefault(selectionId) ?? [];
            var classAnswers = answerIds.Where(id => _pack.Elements.TryGetValue(id, out var item)
                && item.Type == "class").ToArray();
            var changesClass = classAnswers.Length != 0
                || oldAdvancement.Entries.Any(entry => entry.Active && entry.SelectionId == selectionId);
            if (changesClass)
            {
                if (classAnswers.Length > 1 || answerIds.Count > 1)
                {
                    throw new CharacterDependencyUnavailableException();
                }
                var entries = oldAdvancement.Entries.Select(entry => entry with { Active = false }).ToList();
                var gains = oldAdvancement.Gains.ToList();
                if (classAnswers.Length == 1)
                {
                    var classId = classAnswers[0];
                    var classElement = _pack.Elements[classId];
                    var shape = AuthoredHitPointGrantShape.Evaluate(_pack, classElement);
                    if (shape.Grant is not { } grant)
                    {
                        throw new CharacterDependencyUnavailableException();
                    }
                    var view = _buildRules.View(oldAdvancement.Version >= 2 ? before : candidate);
                    if (!view.DecisionOrigins.TryGetValue(selectionId, out var origin)
                        || oldAdvancement.Version == 1
                            && !view.OccurrenceKeys.Contains(OccurrenceKey.Answer(origin.Owner, origin.LocalId, classId))
                        || oldAdvancement.Version >= 2
                            && !view.Selections.Any(selection => selection.Id == selectionId
                                && selection.CandidateResults.Any(result => result.Element.Id == classId
                                    && result.Eligibility.State == EligibilityState.Eligible)))
                    {
                        throw new ArgumentException("The authored class Selection is unavailable.");
                    }
                    var owner = oldAdvancement.Version >= 2
                        ? view.CaptureOwner(selectionId, Content.CharacterElementId) : null;
                    if (owner is not null && !oldAdvancement.AllowsClassOwner(selectionId, owner))
                    {
                        throw new ArgumentException("This retained class choice has a different decision owner.");
                    }
                    var retained = entries.FindIndex(entry => entry.SelectionId == selectionId && entry.ClassElementId == classId);
                    if (retained >= 0)
                    {
                        entries[retained] = entries[retained] with { Active = true };
                    }
                    else
                    {
                        var entryId = Guid.NewGuid();
                        entries.Add(new AuthoredClassEntry(entryId, classId, selectionId, 1, true)
                        {
                            OwnerEvidence = owner is null ? null : AuthoredOwnerEvidence.Captured(owner),
                            SourcePreviewOperationIds = oldAdvancement.Version == 3 ? [] : null
                        });
                        gains.Add(new(Guid.NewGuid(), entryId, grant.Id, grant.Target!, 1,
                            "automatic-starting", null, null, "pending", null, null));
                    }
                }
                newAdvancement = new(oldAdvancement.Version, entries, gains);
                newFacts = newFacts with { AuthoredAdvancement = newAdvancement };
                candidate = new CharacterComposition(((CharacterComposition)candidate).Build, newFacts);
            }
        }
        if (oldAdvancement.Version == 1 && !IsSafeCorrectionTransition(before, candidate, context.Acceptance)
            && !IsCompatibleLegacyCandidate(before, candidate))
        {
            var baselines = DeriveLegacyBaselines(before);
            var entries = newAdvancement.Entries.Select(entry =>
            {
                if (baselines.TryGetValue(entry.EntryId, out var baseline))
                {
                    return entry with { OwnerEvidence = baseline };
                }
                if (context.Kind != CompositionEditKind.Choice || context.SelectionId != entry.SelectionId)
                {
                    throw new InvalidSavedBuildCompositionException("A new authored entry requires its qualified Choice.");
                }
                var view = _buildRules.View(before);
                return entry with
                {
                    OwnerEvidence = AuthoredOwnerEvidence.Captured(
                        view.CaptureOwner(entry.SelectionId, Content.CharacterElementId))
                };
            }).ToArray();
            newAdvancement = new(2, entries, newAdvancement.Gains);
            newFacts = newFacts with { AuthoredAdvancement = newAdvancement };
            candidate = new CharacterComposition(((CharacterComposition)candidate).Build, newFacts);
        }
        if (newAdvancement.Version >= 2)
        {
            newAdvancement = ReconcileSelectedSlots(candidate);
            newFacts = newFacts with { AuthoredAdvancement = newAdvancement };
            candidate = new CharacterComposition(((CharacterComposition)candidate).Build, newFacts);
        }
        ValidatePersistedComposition(candidate);
        var active = newAdvancement.Entries.SingleOrDefault(entry => entry.Active);
        if (active is not null && newAdvancement.Gains.Any(gain => gain.EntryId == active.EntryId && gain.State == "pending"))
        {
            var starting = newAdvancement.Gains.Single(gain => gain.EntryId == active.EntryId
                && gain.Kind == "automatic-starting");
            var mechanic = _pack.Elements[starting.ElementId].Property<HitPointGainComponent>()!;
            var abilityId = mechanic.Modifier[..^".modifier".Length];
            var ability = _buildRules.View(candidate).Abilities.SingleOrDefault(item => item.Id == abilityId);
            if (ability is { IsFallback: false, Input: not null, Modifier: not null })
            {
                var accepted = newAdvancement.Gains.Select(gain =>
                {
                    if (gain.EntryId != active.EntryId || gain.AttainedLevel > active.Level || gain.State != "pending"
                        || correctionTarget is not null && gain.GainId != correctionTarget)
                    {
                        return gain;
                    }
                    var raw = gain.Kind == "automatic-starting" ? mechanic.Die : gain.RawInput!.Value;
                    var proposed = gain with
                    {
                        State = "accepted",
                        ModifierAtGain = ability.Modifier,
                        AcceptedBase = HitPointGainMechanic.AcceptedBase(raw, ability.Modifier.Value,
                            gain.Kind is "physical-roll" or "application-roll")
                    };
                    return HasRealGainModifier(candidate, newAdvancement, proposed) ? proposed : gain;
                }).ToArray();
                newFacts = newFacts with
                {
                    AuthoredAdvancement = new(newAdvancement.Version, newAdvancement.Entries, accepted)
                };
                candidate = new CharacterComposition(((CharacterComposition)candidate).Build, newFacts);
                ValidatePersistedComposition(candidate);
            }
        }
        return candidate;
    }

    private bool IsCompatibleLegacyCandidate(ICharacterComposition before, ICharacterComposition candidate)
    {
        try
        {
            ValidatePersistedComposition(candidate);
            var oldFacts = BuildRules.Facts(before);
            var nextFacts = BuildRules.Facts(candidate);
            var old = oldFacts.AuthoredAdvancement!;
            var next = nextFacts.AuthoredAdvancement!;
            return old.Entries.All(entry =>
                next.Entries.SingleOrDefault(item => item.EntryId == entry.EntryId) is { } current
                && LegacyOwner(oldFacts, old, entry).SamePath(LegacyOwner(nextFacts, next, current)));
        }
        catch (InvalidSavedBuildCompositionException)
        {
            return false;
        }
    }

    private static bool IsSafeLevelTransition(AuthoredAdvancementFacts before, AuthoredAdvancementFacts after,
        EditAcceptanceCandidate acceptance)
    {
        var active = before.Entries.SingleOrDefault(entry => entry.Active);
        if (active is null || before.Entries.Count != after.Entries.Count
            || before.Entries.Where(entry => entry.EntryId != active.EntryId)
                .Any(entry => !after.Entries.Contains(entry))
            || after.Entries.SingleOrDefault(entry => entry.EntryId == active.EntryId) is not { } changed
            || changed with
            {
                Level = active.Level,
                SourcePreviewOperationIds = active.SourcePreviewOperationIds
            } != active
            || before.Gains.Any(gain => !after.Gains.Contains(gain)))
        {
            return false;
        }
        var added = after.Gains.Where(gain => !before.Gains.Contains(gain)).ToArray();
        var required = Enumerable.Range(1, changed.Level)
            .Where(level => before.Gains.All(gain => gain.EntryId != active.EntryId || gain.AttainedLevel != level));
        return added.All(gain => gain.EntryId == active.EntryId
                && gain.Kind is "fixed" or "physical-roll" or "application-roll"
                && gain.State == "pending"
                && (gain.Kind == "application-roll"
                    ? gain.RollOperationId == acceptance.OperationId
                    : gain.RollOperationId is null))
            && added.Select(gain => gain.AttainedLevel).Order().SequenceEqual(required);
    }

    private bool IsSafeCorrectionTransition(ICharacterComposition before, ICharacterComposition candidate,
        EditAcceptanceCandidate acceptance)
    {
        var oldFacts = BuildRules.Facts(before);
        var nextFacts = BuildRules.Facts(candidate);
        var old = oldFacts.AuthoredAdvancement!;
        var next = nextFacts.AuthoredAdvancement!;
        if (acceptance.OperationId == Guid.Empty || old.Version is not (1 or 2 or 3) || next.Version != 3
            || old.Entries.Count != next.Entries.Count || old.Gains.Count != next.Gains.Count)
        {
            return false;
        }
        var changed = old.Gains.Where(gain =>
            next.Gains.SingleOrDefault(item => item.GainId == gain.GainId) is not { } current
            || current != gain).ToArray();
        if (changed.Length != 1 || changed[0].State is not ("accepted" or "pending")
            || changed[0].Kind == "automatic-starting")
        {
            return false;
        }
        var updated = next.Gains.Single(item => item.GainId == changed[0].GainId);
        if (updated.LastCorrectionOperationId != acceptance.OperationId
            || updated.EntryId != changed[0].EntryId || updated.GrantId != changed[0].GrantId
            || updated.ElementId != changed[0].ElementId || updated.AttainedLevel != changed[0].AttainedLevel
            || updated.State != changed[0].State || updated.ModifierAtGain != changed[0].ModifierAtGain
            || updated.Kind is not ("fixed" or "physical-roll" or "application-roll")
            || updated.RollOperationId != (updated.Kind == "application-roll" ? acceptance.OperationId : null)
            || updated.State == "pending" && updated.AcceptedBase is not null)
        {
            return false;
        }
        if (!SourceSetsEqual(ToSourceSets(next), DeriveSourceSets(old)))
        {
            return false;
        }
        var baselines = old.Version == 1 ? DeriveLegacyBaselines(before) : null;
        return old.Entries.All(entry =>
            next.Entries.SingleOrDefault(item => item.EntryId == entry.EntryId) is { } current
            && current.ClassElementId == entry.ClassElementId && current.SelectionId == entry.SelectionId
            && current.Level == entry.Level && current.Active == entry.Active
            && JsonSerializer.Serialize(current.OwnerEvidence)
                == JsonSerializer.Serialize(entry.OwnerEvidence ?? baselines![entry.EntryId]))
            && JsonSerializer.Serialize(new CharacterComposition(((CharacterComposition)before).Build,
                oldFacts with { AuthoredAdvancement = null }))
                == JsonSerializer.Serialize(new CharacterComposition(((CharacterComposition)candidate).Build,
                    nextFacts with { AuthoredAdvancement = null }));
    }

    private BuildOccurrenceGraph BuildGraph(BuildFacts facts)
    {
        var sources = facts.SourceIds ?? _pack.Sources.Keys.Order(StringComparer.Ordinal).ToArray();
        var graph = new BuildOccurrenceGraph(_pack, BuildEvaluationIntent.FromCompositionFacts(facts, sources),
            null, _ => false, _buildRules.CanApplyFeatMechanics, facts.AuthoredAdvancement);
        void ApplyAll()
        {
            graph.Apply(Content.CharacterElementId, Content.CharacterElementId, 0);
            foreach (var offer in _pack.Elements[Content.CharacterElementId].CharacterOptions.SelectMany(group => group.Offers))
            {
                var enabled = facts.OptionOverrides.TryGetValue(offer.Id, out var value)
                    ? value : offer.DefaultEnabled ?? _pack.Elements[offer.TargetElementId].OptionDefault ?? false;
                if (enabled)
                {
                    graph.Apply(offer.TargetElementId, $"{Content.CharacterElementId}/option/{offer.Id}", 1,
                        key: OccurrenceKey.Grant(graph.OccurrenceKeys[Content.CharacterElementId],
                            offer.Id, offer.TargetElementId), isCharacterOption: true);
                }
            }
        }
        ApplyAll();
        graph.ExcludeDuplicateOccurrences();
        if (graph.Excluded.Count > 0)
        {
            graph.Clear();
            ApplyAll();
        }
        return graph;
    }

    private static void ValidateGains(AuthoredAdvancementFacts facts, AuthoredClassEntry entry,
        HitPointProgressionContext binding)
    {
        ValidateGains(facts, entry, binding.Declaration, binding.AuthoredMechanic!,
            binding.Origin.First, binding.Origin.Second!);
    }

    private static void ValidateGains(AuthoredAdvancementFacts facts, AuthoredClassEntry entry,
        ProgressionDeclaration declaration, HitPointGainComponent mechanic, string grantId, string targetId)
    {
        if (entry.Level < declaration.Minimum || entry.Level > declaration.Maximum)
        {
            throw new InvalidSavedBuildCompositionException("The retained class level is outside its declaration.");
        }
        foreach (var gain in facts.Gains.Where(item => item.EntryId == entry.EntryId))
        {
            var raw = gain.Kind == "automatic-starting" ? mechanic.Die : gain.RawInput!.Value;
            if (gain.GrantId != grantId || gain.ElementId != targetId
                || gain.AttainedLevel > declaration.Maximum
                || raw < 1 || raw > mechanic.Die || gain.Kind == "fixed" && raw != mechanic.Fixed
                || gain.State == "accepted" && (gain.ModifierAtGain is < -5 or > 10
                    || gain.AcceptedBase != HitPointGainMechanic.AcceptedBase(raw, gain.ModifierAtGain!.Value,
                        gain.Kind is "physical-roll" or "application-roll")))
            {
                throw new InvalidSavedBuildCompositionException("A retained gain conflicts with its exact authored declaration.");
            }
        }
    }
}

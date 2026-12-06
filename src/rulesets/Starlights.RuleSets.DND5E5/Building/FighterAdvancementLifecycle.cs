using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Applies explicit Fighter-level edits to durable DND advancement facts and projects fixed Hit Points.
/// </summary>
public sealed class FighterAdvancementLifecycle
{
    private const string _fighterElementId = "srd521:class:fighter";
    private readonly ContentPack _pack;
    private readonly FighterAdvancementProperty _advancement;
    private readonly int _factVersion;

    /// <summary>
    /// Creates the lifecycle for one validated, pinned Fighter declaration.
    /// </summary>
    public FighterAdvancementLifecycle(ContentPack pack, FighterAdvancementProperty advancement)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(advancement);
        if (!pack.Elements.TryGetValue(_fighterElementId, out var fighter)
            || fighter.Property<FighterAdvancementProperty>() is not { } pinned
            || !pinned.HasSameDeclarationAs(advancement)
            || pack.PackId != "srd-5.2.1-f05"
            || pack.Version is not ("1.0.0" or "1.1.0" or "1.2.0" or "1.3.0"))
        {
            throw new InvalidOperationException("The Fighter advancement lifecycle requires the exact pinned F05 declaration.");
        }

        _pack = pack;
        _advancement = pinned;
        _factVersion = pack.Version == "1.0.0" ? 1 : 2;
    }

    /// <summary>
    /// Creates the stable level-one Fighter entry and its distinct automatic starting-gain intent.
    /// </summary>
    public FighterAdvancementFacts StartFighter(
        FighterAdvancementFacts facts,
        Guid entryId,
        string grantOccurrence,
        int? currentConstitutionModifier)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ValidateVersion(facts);
        ValidateModifier(currentConstitutionModifier);
        if (entryId == Guid.Empty || string.IsNullOrWhiteSpace(grantOccurrence) || facts.Entries.Count != 0)
        {
            throw new ArgumentException("A new Fighter entry requires an unused identity and grant occurrence.");
        }

        var id = entryId.ToString("D");
        var entry = new FighterAdvancementFacts.ClassEntry(id, _fighterElementId, grantOccurrence, 0, 1, true);
        var startingGain = CreateGain(id, 1, FighterAdvancementFacts.HitPointGainRole.PrimaryStarting,
            FighterAdvancementFacts.HitPointGainMethod.Starting, _advancement.HitPointDie, currentConstitutionModifier);
        var result = facts.With(entries: [entry], hitPointGains: [startingGain]);
        result.ValidateStructure();
        return result;
    }

    /// <summary>
    /// Applies a revision-candidate Fighter class level and resolves only active pending gains
    /// supported by the supplied real Constitution modifier.
    /// </summary>
    public FighterAdvancementFacts SetFighterLevel(
        FighterAdvancementFacts facts,
        string entryId,
        int targetClassLevel,
        IReadOnlyList<FixedGainIntent> newGains,
        int? currentConstitutionModifier)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(newGains);
        ValidateVersion(facts);
        ValidateModifier(currentConstitutionModifier);
        if (targetClassLevel is < 1 or > 20)
        {
            throw new ArgumentOutOfRangeException(nameof(targetClassLevel), "Fighter Class Level must be from 1 through 20.");
        }

        var entry = facts.Entries.SingleOrDefault(candidate => candidate.EntryId == entryId)
            ?? throw new ArgumentException("The Fighter entry is unavailable.", nameof(entryId));
        if (!entry.Active || entry.ClassElementId != _fighterElementId)
        {
            throw new ArgumentException("Only an active pinned Fighter entry can be advanced.", nameof(entryId));
        }

        var entryGains = facts.HitPointGains.Where(gain => gain.EntryId == entry.EntryId).ToArray();
        var expectedNewLevels = targetClassLevel > entry.ClassLevel
            ? Enumerable.Range(entry.ClassLevel + 1, targetClassLevel - entry.ClassLevel)
                .Where(level => entryGains.All(gain => gain.ClassLevel != level)).ToArray()
            : [];
        if (newGains.Any(gain => gain is null)
            || newGains.Select(gain => gain.ClassLevel).Distinct().Count() != newGains.Count
            || !newGains.Select(gain => gain.ClassLevel).Order().SequenceEqual(expectedNewLevels.Order()))
        {
            throw new ArgumentException("One explicit fixed-gain intent is required for every newly attained level.", nameof(newGains));
        }

        var gains = facts.HitPointGains.ToList();
        foreach (var intent in newGains)
        {
            if (intent.Method != FighterAdvancementFacts.HitPointGainMethod.Fixed)
            {
                throw new ArgumentException("US01 accepts only an explicit fixed gain for later Fighter levels.", nameof(newGains));
            }

            var declaration = _advancement.ClassLevels.SingleOrDefault(level => level.Level == intent.ClassLevel)
                ?.FixedHitPointGain;
            if (declaration is null
                || declaration.AbilityModifier != "constitution"
                || declaration.Base < 1)
            {
                throw new ArgumentException("The pinned Fighter level does not declare the supported fixed gain.", nameof(newGains));
            }

            gains.Add(CreateGain(entry.EntryId, intent.ClassLevel,
                FighterAdvancementFacts.HitPointGainRole.ClassLevelGain,
                FighterAdvancementFacts.HitPointGainMethod.Fixed, declaration.Base, currentConstitutionModifier));
        }

        var updatedEntry = entry with { ClassLevel = targetClassLevel };
        var entries = facts.Entries.Select(candidate => candidate.EntryId == entryId ? updatedEntry : candidate).ToArray();
        var resolvedGains = gains.Select(gain =>
        {
            if (gain.EntryId != entryId
                || gain.ClassLevel > targetClassLevel
                || gain.State != FighterAdvancementFacts.HitPointGainState.Pending
                || currentConstitutionModifier is null)
            {
                return gain;
            }

            return gain with
            {
                State = FighterAdvancementFacts.HitPointGainState.Accepted,
                ConstitutionModifierAtGain = currentConstitutionModifier.Value,
                AcceptedBase = AcceptedBase(gain.Method, gain.RawInput, currentConstitutionModifier.Value)
            };
        }).ToArray();

        var result = facts.With(entries: entries, hitPointGains: resolvedGains);
        result.ValidateStructure();
        ValidateClassChoices(result);
        return result;
    }

    /// <summary>
    /// Applies a DND5E5 level edit with explicit fixed, application-roll or physical-roll gain facts.
    /// Application dice are supplied by the accepted operation workflow; this method never rolls.
    /// </summary>
    public FighterAdvancementFacts SetFighterLevelWithGainIntents(
        FighterAdvancementFacts facts,
        string entryId,
        int targetClassLevel,
        IReadOnlyList<HitPointGainIntent> newGains,
        int? currentConstitutionModifier)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(newGains);
        ValidateVersion(facts);
        ValidateModifier(currentConstitutionModifier);
        if (targetClassLevel is < 1 or > 20)
        {
            throw new ArgumentOutOfRangeException(nameof(targetClassLevel),
                "Fighter Class Level must be from 1 through 20.");
        }

        var currentFacts = facts.UpgradeForWrite();
        var entry = currentFacts.Entries.SingleOrDefault(candidate => candidate.EntryId == entryId)
            ?? throw new ArgumentException("The Fighter entry is unavailable.", nameof(entryId));
        if (!entry.Active || entry.ClassElementId != _fighterElementId)
        {
            throw new ArgumentException("Only an active pinned Fighter entry can be advanced.", nameof(entryId));
        }

        var entryGains = currentFacts.HitPointGains.Where(gain => gain.EntryId == entry.EntryId).ToArray();
        var expectedNewLevels = targetClassLevel > entry.ClassLevel
            ? Enumerable.Range(entry.ClassLevel + 1, targetClassLevel - entry.ClassLevel)
                .Where(level => entryGains.All(gain => gain.ClassLevel != level)).ToArray()
            : [];
        if (newGains.Any(gain => gain is null)
            || newGains.Select(gain => gain.ClassLevel).Distinct().Count() != newGains.Count
            || !newGains.Select(gain => gain.ClassLevel).Order().SequenceEqual(expectedNewLevels.Order()))
        {
            throw new ArgumentException(
                "One explicit gain intent is required for every newly attained level.", nameof(newGains));
        }

        var gains = currentFacts.HitPointGains.ToList();
        foreach (var intent in newGains)
        {
            var declaration = _advancement.ClassLevels.SingleOrDefault(level => level.Level == intent.ClassLevel)
                ?.FixedHitPointGain;
            if (declaration is null || declaration.AbilityModifier != "constitution" || declaration.Base < 1)
            {
                throw new ArgumentException(
                    "The pinned Fighter level does not declare the supported Hit Point gain.", nameof(newGains));
            }

            int rawInput;
            switch (intent.Method)
            {
                case FighterAdvancementFacts.HitPointGainMethod.Fixed when intent.RawInput is null:
                    rawInput = declaration.Base;
                    break;
                case FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll
                    or FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll
                    when intent.RawInput is >= 1 && intent.RawInput <= _advancement.HitPointDie:
                    rawInput = intent.RawInput.Value;
                    break;
                default:
                    throw new ArgumentException(
                        "A fixed gain has no raw die input and a rolled gain must match the pinned die.",
                        nameof(newGains));
            }

            gains.Add(CreateGain(entry.EntryId, intent.ClassLevel,
                FighterAdvancementFacts.HitPointGainRole.ClassLevelGain, intent.Method,
                rawInput, currentConstitutionModifier));
        }

        var updatedEntry = entry with { ClassLevel = targetClassLevel };
        var entries = currentFacts.Entries
            .Select(candidate => candidate.EntryId == entryId ? updatedEntry : candidate).ToArray();
        var resolvedGains = gains.Select(gain =>
        {
            if (gain.EntryId != entryId
                || gain.ClassLevel > targetClassLevel
                || gain.State != FighterAdvancementFacts.HitPointGainState.Pending
                || currentConstitutionModifier is null)
            {
                return gain;
            }

            return gain with
            {
                State = FighterAdvancementFacts.HitPointGainState.Accepted,
                ConstitutionModifierAtGain = currentConstitutionModifier.Value,
                AcceptedBase = AcceptedBase(gain.Method, gain.RawInput, currentConstitutionModifier.Value)
            };
        }).ToArray();

        var result = currentFacts.With(entries: entries, hitPointGains: resolvedGains);
        result.ValidateStructure();
        ValidateClassChoices(result);
        ValidateVersion(result);
        return result;
    }

    /// <summary>
    /// Replaces the effective method and input of one stable class-level gain and links it to
    /// the accepted correction operation. This method never generates an application die.
    /// </summary>
    public FighterAdvancementFacts CorrectHitPointGain(
        FighterAdvancementFacts facts,
        Guid gainId,
        Guid operationId,
        FighterAdvancementFacts.HitPointGainMethod method,
        int? rawInput)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ValidateVersion(facts);
        if (gainId == Guid.Empty || operationId == Guid.Empty
            || method is not (FighterAdvancementFacts.HitPointGainMethod.Fixed
                or FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll
                or FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll))
        {
            throw new FighterHitPointGainCorrectionException(
                FighterHitPointGainCorrectionException.FailureKind.InvalidInput);
        }

        var currentFacts = facts.UpgradeForWrite();
        if (currentFacts.HitPointGains.Any(gain => gain.LastCorrectionOperationId == operationId))
        {
            throw new FighterHitPointGainCorrectionException(
                FighterHitPointGainCorrectionException.FailureKind.OperationIdentityConflict);
        }

        var gainIdentity = gainId.ToString("D");
        var target = currentFacts.HitPointGains.SingleOrDefault(gain => gain.GainId == gainIdentity);
        if (target is null
            || target.Role != FighterAdvancementFacts.HitPointGainRole.ClassLevelGain
            || target.ClassLevel is < 2 or > 20)
        {
            throw new FighterHitPointGainCorrectionException(
                FighterHitPointGainCorrectionException.FailureKind.GainUnavailable);
        }

        var declaration = _advancement.ClassLevels.SingleOrDefault(level => level.Level == target.ClassLevel)
            ?.FixedHitPointGain;
        if (declaration is null || declaration.AbilityModifier != "constitution" || declaration.Base < 1)
        {
            throw new FighterHitPointGainCorrectionException(
                FighterHitPointGainCorrectionException.FailureKind.GainUnavailable);
        }

        var correctedRawInput = method switch
        {
            FighterAdvancementFacts.HitPointGainMethod.Fixed when rawInput is null => declaration.Base,
            FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll
                or FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll
                when rawInput is >= 1 && rawInput <= _advancement.HitPointDie => rawInput.Value,
            _ => throw new FighterHitPointGainCorrectionException(
                FighterHitPointGainCorrectionException.FailureKind.InvalidInput)
        };

        var constitutionModifier = target.State == FighterAdvancementFacts.HitPointGainState.Accepted
            ? target.ConstitutionModifierAtGain
            : null;
        var corrected = target with
        {
            Method = method,
            RawInput = correctedRawInput,
            State = constitutionModifier is null
                ? FighterAdvancementFacts.HitPointGainState.Pending
                : FighterAdvancementFacts.HitPointGainState.Accepted,
            ConstitutionModifierAtGain = constitutionModifier,
            AcceptedBase = constitutionModifier is null
                ? null
                : AcceptedBase(method, correctedRawInput, constitutionModifier.Value),
            LastCorrectionOperationId = operationId
        };

        var gains = currentFacts.HitPointGains
            .Select(gain => gain.GainId == gainIdentity ? corrected : gain).ToArray();
        var result = currentFacts.With(hitPointGains: gains);
        result.ValidateStructure();
        ValidateClassChoices(result);
        ValidateVersion(result);
        return result;
    }

    /// <summary>
    /// Classifies retained class answers against pinned declarations and available level context.
    /// This projection fails closed when complete Character qualification context is unavailable.
    /// </summary>
    public IReadOnlyList<ClassChoiceProjection> RevalidateClassChoices(FighterAdvancementFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ValidateVersion(facts);
        var entries = facts.Entries.ToDictionary(entry => entry.EntryId, StringComparer.Ordinal);
        return Array.AsReadOnly(facts.ClassChoices.Select(choice =>
        {
            var rootMastery = FighterAdvancementReferenceValidator.RootMasteryRule(_pack, choice) is not null;
            var rootEntry = rootMastery ? entries.GetValueOrDefault(choice.EntryId) : null;
            var capacity = ProjectSelectionCapacity(
                rootMastery
                    ? _advancement.ClassLevels.SingleOrDefault(level => level.Level == rootEntry?.ClassLevel)?.WeaponMasteryChoices
                    : ResolveDeclaredSelectionCount(_advancement, choice),
                choice.Answers.Count);
            var referenceValid = FighterAdvancementReferenceValidator.IsChoiceReferenceSupported(
                _pack, _advancement, choice)
                && (!rootMastery || rootEntry is not null
                    && choice.GrantPath.SequenceEqual([rootEntry.GrantOccurrence, rootEntry.ClassElementId], StringComparer.Ordinal));
            ClassChoiceState state;
            string reason;
            if (!referenceValid)
            {
                state = ClassChoiceState.Invalid;
                reason = "The retained answer is not valid for the pinned decision.";
            }
            else
            {
                var requiredLevel = ChoiceClassLevel(choice);
                var selectedSubclass = HasRequiredSubclass(choice, facts);
                var available = requiredLevel is not null
                    && entries.TryGetValue(choice.EntryId, out var entry)
                    && entry.Active
                    && requiredLevel.Value <= entry.ClassLevel
                    && selectedSubclass;
                if (!available)
                {
                    state = ClassChoiceState.Dormant;
                    reason = "The granting class level or required parent subclass is not currently active.";
                }
                else if (_factVersion == 2 && capacity is { ExcessCount: > 0 })
                {
                    state = ClassChoiceState.Invalid;
                    reason = "The retained answers exceed this Selection's declared count.";
                }
                else
                {
                    state = ClassChoiceState.Unverified;
                    reason = "Complete current Character qualification context is unavailable; eligibility is not verified.";
                }
            }

            var reasons = new List<string> { reason };
            if (capacity is { ExcessCount: > 0 } && state != ClassChoiceState.Invalid)
            {
                reasons.Add("The retained answers exceed this Selection's declared count.");
            }

            var contributions = ProjectContributingAnswerIds(
                state, capacity, choice.Answers, Array.Empty<string>());
            return new ClassChoiceProjection(
                choice, state, Array.AsReadOnly(reasons.ToArray()), capacity, contributions);
        }).ToArray());
    }

    internal static int? ResolveDeclaredSelectionCount(
        FighterAdvancementProperty advancement,
        FighterAdvancementFacts.ClassChoice choice)
    {
        if (choice.GrantPath.Count == 2
            && StringComparer.Ordinal.Equals(choice.GrantPath[0], _fighterElementId)
            && TryReadCanonicalLevel(choice.GrantPath[1], "class-level:", out var classLevel))
        {
            var declarations = advancement.ClassLevels
                .Where(level => level.Level == classLevel)
                .Take(2)
                .ToArray();
            if (declarations.Length != 1)
            {
                return null;
            }

            var declaration = declarations[0];
            return choice.DecisionId switch
            {
                "subclass" when declaration.SubclassChoice is not null => 1,
                "advancement" when declaration.AdvancementChoice is not null => 1,
                _ => null
            };
        }

        if (choice.GrantPath.Count == 3
            && StringComparer.Ordinal.Equals(choice.GrantPath[0], _fighterElementId)
            && TryReadCanonicalLevel(choice.GrantPath[2], "subclass-level:", out var subclassLevel))
        {
            var subclasses = advancement.Subclasses
                .Where(candidate => StringComparer.Ordinal.Equals(candidate.Id, choice.GrantPath[1]))
                .Take(2)
                .ToArray();
            if (subclasses.Length != 1)
            {
                return null;
            }

            var levels = subclasses[0].Levels
                .Where(candidate => candidate.Level == subclassLevel)
                .Take(2)
                .ToArray();
            if (levels.Length != 1)
            {
                return null;
            }

            var level = levels[0];
            return level?.Choice is { } declaredChoice
                && StringComparer.Ordinal.Equals(choice.DecisionId, declaredChoice.Type)
                    ? declaredChoice.Count
                    : null;
        }

        return null;
    }

    internal static SelectionCapacityProjection? ProjectSelectionCapacity(
        int? declaredCount,
        int recordedCount)
    {
        if (declaredCount is null)
        {
            return null;
        }

        return new SelectionCapacityProjection(
            declaredCount.Value,
            recordedCount,
            Math.Max(0, declaredCount.Value - recordedCount),
            Math.Max(0, recordedCount - declaredCount.Value));
    }

    internal static IReadOnlyList<string> ProjectContributingAnswerIds(
        ClassChoiceState state,
        SelectionCapacityProjection? capacity,
        IReadOnlyList<string> retainedAnswerIds,
        IReadOnlyCollection<string> positivelyEligibleAnswerIds)
    {
        if (state != ClassChoiceState.Active || capacity is null || capacity.ExcessCount > 0)
        {
            return Array.Empty<string>();
        }

        return Array.AsReadOnly(retainedAnswerIds
            .Where(answer => positivelyEligibleAnswerIds.Contains(answer, StringComparer.Ordinal))
            .ToArray());
    }

    private bool HasRequiredSubclass(
        FighterAdvancementFacts.ClassChoice choice,
        FighterAdvancementFacts facts)
    {
        var requiredSubclass = RequiredSubclass(choice);
        if (requiredSubclass is null)
        {
            return true;
        }

        var subclass = _advancement.Subclasses.SingleOrDefault(candidate =>
            StringComparer.Ordinal.Equals(candidate.Id, requiredSubclass));
        if (subclass is null)
        {
            return false;
        }

        var parentChoice = facts.ClassChoices.SingleOrDefault(candidate =>
            candidate.EntryId == choice.EntryId
            && candidate.DecisionId == "subclass"
            && candidate.GrantPath.SequenceEqual(
                [_fighterElementId, $"class-level:{subclass.Level}"],
                StringComparer.Ordinal));
        return parentChoice is not null
            && FighterAdvancementReferenceValidator.IsChoiceReferenceSupported(
                _pack, _advancement, parentChoice)
            && parentChoice.Answers.Contains(requiredSubclass, StringComparer.Ordinal);
    }

    /// <summary>
    /// Projects maximum Hit Points and per-gain current adjustments without changing persisted facts.
    /// </summary>
    public HitPointProjection ProjectHitPoints(
        FighterAdvancementFacts facts,
        int? currentConstitutionModifier)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ValidateVersion(facts);
        ValidateModifier(currentConstitutionModifier);
        var entries = facts.Entries.ToDictionary(entry => entry.EntryId, StringComparer.Ordinal);
        var gainProjections = facts.HitPointGains.Select(gain =>
        {
            var entry = entries[gain.EntryId];
            var active = entry.Active && gain.ClassLevel <= entry.ClassLevel;
            int? adjustment = active && gain.State == FighterAdvancementFacts.HitPointGainState.Accepted
                && currentConstitutionModifier is not null
                ? currentConstitutionModifier.Value - gain.ConstitutionModifierAtGain!.Value
                : null;
            int? contribution = adjustment is not null
                ? checked(gain.AcceptedBase!.Value + adjustment.Value)
                : null;
            return new HitPointGainProjection(gain, active, adjustment, contribution);
        }).ToArray();

        var activeEntries = facts.Entries.Where(entry => entry.Active).ToArray();
        var activeGains = gainProjections.Where(gain => gain.IsActive).ToArray();
        (int? Adjustment, int? Contribution)? migration = facts.Version == 5
            ? ProjectMigrationBaseline(facts, currentConstitutionModifier)
            : null;
        var resolved = currentConstitutionModifier is not null
            && activeEntries.Length > 0
            && activeGains.All(gain => gain.Gain.State == FighterAdvancementFacts.HitPointGainState.Accepted)
            && (migration is null || migration.Value.Contribution is not null);
        int? maximum = resolved
            ? Math.Max(1, checked(activeGains.Sum(gain => gain.CurrentContribution!.Value)
                + (migration?.Contribution ?? 0)))
            : null;
        return new HitPointProjection(activeEntries.Sum(entry => entry.ClassLevel), maximum,
            currentConstitutionModifier is not null, Array.AsReadOnly(gainProjections))
        {
            MigrationBaseline = migration
        };
    }

    // The modifier must come from valid, non-fallback input in the active Fighter context.
    internal static (int? Adjustment, int? Contribution) ProjectMigrationBaseline(
        FighterAdvancementFacts facts, int? currentConstitutionModifier)
    {
        ArgumentNullException.ThrowIfNull(facts);
        facts.ValidateStructure();
        ValidateModifier(currentConstitutionModifier);
        if (facts.Version != 5 || facts.MigrationBaseline is not { } baseline)
        {
            throw new InvalidSavedBuildCompositionException("The migrated Fighter baseline is unavailable.");
        }

        if (facts.Entries[0].Active && baseline.Status == FighterMigrationBaselineStatus.Pending
            && currentConstitutionModifier is not null)
        {
            throw new InvalidSavedBuildCompositionException(
                "A Fighter migration baseline was not resolved at its first eligible revision.");
        }

        if (!facts.Entries[0].Active || baseline.Resolution is not { } resolution || currentConstitutionModifier is null)
        {
            return (null, null);
        }

        var adjustment = currentConstitutionModifier.Value - resolution.EffectiveConstitutionModifier;
        return (adjustment, checked(resolution.BaselineBase + adjustment));
    }

    /// <summary>
    /// Projects automatic Fighter progression from the active entry and its pinned declarations.
    /// Subclass and selected feat effects are deliberately excluded until qualified independently.
    /// </summary>
    public FighterProgressionProjection? ProjectFighterProgression(FighterAdvancementFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ValidateVersion(facts);
        var entry = facts.Entries.SingleOrDefault(candidate => candidate.Active);
        if (entry is null)
        {
            return null;
        }

        if (entry.ClassElementId != _fighterElementId)
        {
            throw new InvalidSavedBuildCompositionException("The active class entry is not the pinned Fighter.");
        }

        return ProjectEntryProgression(entry);
    }

    internal FighterProgressionProjection? ProjectFighterProgression(Migration.ValidatedFighterRootContext root)
    {
        if (!ReferenceEquals(root.Pack, _pack))
        {
            throw new InvalidSavedBuildCompositionException("The Fighter root proof belongs to different target declarations.");
        }
        return root.Active ? ProjectEntryProgression(root.Entry) : null;
    }

    private FighterProgressionProjection ProjectEntryProgression(FighterAdvancementFacts.ClassEntry entry)
    {
        var levels = _advancement.ClassLevels.Where(level => level.Level <= entry.ClassLevel)
            .OrderBy(level => level.Level).ToArray();
        var current = levels.Single(level => level.Level == entry.ClassLevel);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var grants = levels.SelectMany(level => level.Grants
                .Where(seen.Add)
                .Select(grant => new FighterProgressionGrant(grant, level.Level)))
            .ToArray();
        return new FighterProgressionProjection(
            entry.EntryId,
            entry.ClassLevel,
            current.WeaponMasteryChoices,
            current.SecondWindUses,
            levels.LastOrDefault(level => level.ActionSurgeUses is not null)?.ActionSurgeUses,
            levels.LastOrDefault(level => level.ExtraAttackCount is not null)?.ExtraAttackCount,
            levels.LastOrDefault(level => level.IndomitableUses is not null)?.IndomitableUses,
            Array.AsReadOnly(grants));
    }

    // Enumerates declared opportunities only. A retained subclass answer is not proof of
    // eligibility; callers must qualify that parent before offering its dependent opportunity.
    internal IReadOnlyList<ClassOpportunity> ProjectClassOpportunities(FighterAdvancementFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ValidateVersion(facts);
        var entry = facts.Entries.SingleOrDefault(candidate => candidate.Active);
        if (entry is null)
        {
            return [];
        }

        if (entry.ClassElementId != _fighterElementId)
        {
            throw new InvalidSavedBuildCompositionException("The active class entry is not the pinned Fighter.");
        }

        var id = Guid.Parse(entry.EntryId);
        var opportunities = new List<ClassOpportunity>();
        foreach (var level in _advancement.ClassLevels.Where(level => level.Level <= entry.ClassLevel)
                     .OrderBy(level => level.Level))
        {
            string[] path = [_fighterElementId, $"class-level:{level.Level}"];
            if (level.SubclassChoice is not null)
            {
                opportunities.Add(new(FighterChoiceIdentity.Selection(id, path, "subclass"),
                    Array.AsReadOnly(path), "subclass", level.Level, 1, null, null));
            }

            if (level.AdvancementChoice is { } choice)
            {
                opportunities.Add(new(FighterChoiceIdentity.Selection(id, path, "advancement"),
                    Array.AsReadOnly(path), "advancement", level.Level, 1,
                    choice.FeatCategoryScope, null));
            }
        }

        foreach (var subclass in _advancement.Subclasses)
        {
            var parentPath = new[] { _fighterElementId, $"class-level:{subclass.Level}" };
            var parent = facts.ClassChoices.SingleOrDefault(choice =>
                choice.EntryId == entry.EntryId && choice.DecisionId == "subclass"
                && choice.GrantPath.SequenceEqual(parentPath, StringComparer.Ordinal));
            if (parent is null || !parent.Answers.Contains(subclass.Id, StringComparer.Ordinal)
                || !FighterAdvancementReferenceValidator.IsChoiceReferenceSupported(_pack, _advancement, parent))
            {
                continue;
            }

            var parentId = FighterChoiceIdentity.Selection(id, parentPath, "subclass");
            foreach (var level in subclass.Levels.Where(level => level.Level <= entry.ClassLevel && level.Choice is not null)
                         .OrderBy(level => level.Level))
            {
                var choice = level.Choice!;
                string[] path = [_fighterElementId, subclass.Id, $"subclass-level:{level.Level}"];
                opportunities.Add(new(FighterChoiceIdentity.Selection(id, path, choice.Type),
                    Array.AsReadOnly(path), choice.Type, level.Level, choice.Count,
                    choice.Type == "fighting-style" ? "fighting-style" : null, parentId));
            }
        }

        return Array.AsReadOnly(opportunities.ToArray());
    }

    internal sealed record ClassOpportunity(string SelectionId, IReadOnlyList<string> GrantPath,
        string DecisionId, int GrantingClassLevel, int Count, string? FeatCategoryScope,
        string? ParentRequiringQualification);

    // Caller must independently qualify the candidate without its own effects, establish
    // this exact parent's contribution and check support in the same authoritative snapshot.
    internal FighterAdvancementFacts SetQualifiedAbilityIncrease(
        FighterAdvancementFacts facts,
        string selectionId,
        string featId,
        string childDecisionId,
        IReadOnlyList<FighterAdvancementFacts.AbilityIncrease> increases,
        FighterFeatQualification.Result qualification,
        ClassChoiceProjection parent,
        CharacterClassLevelContext? classContext)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(increases);
        ArgumentNullException.ThrowIfNull(qualification);
        ArgumentNullException.ThrowIfNull(parent);
        ValidateVersion(facts);
        if (_factVersion != 2 || qualification.CandidateId != featId || qualification.CategoryScope != "any"
            || qualification.State != FeatPrerequisiteEvaluator.State.Eligible
            || qualification.Reasons.Count != 0
            || !FighterChoiceIdentity.TryReadSelection(selectionId, out var origin)
            || origin is null || string.IsNullOrWhiteSpace(featId) || string.IsNullOrWhiteSpace(childDecisionId))
        {
            throw new ArgumentException("The selected numeric feat decision is unavailable.");
        }

        var choice = facts.ClassChoices.SingleOrDefault(candidate =>
            candidate.EntryId == origin.EntryId.ToString("D")
            && candidate.DecisionId == origin.DecisionId
            && candidate.GrantPath.SequenceEqual(origin.GrantPath, StringComparer.Ordinal));
        var activeLevel = facts.Entries.SingleOrDefault(entry => entry.EntryId == origin.EntryId.ToString("D") && entry.Active)
            ?.ClassLevel;
        if (choice is null || activeLevel is null || classContext is null
            || !ReferenceEquals(classContext.Entries, facts.Entries)
            || qualification.CharacterLevel != classContext.CharacterLevel
            || choice.Answers.Count != 1 || choice.Answers[0] != featId
            || !ReferenceEquals(parent.Choice, choice) || parent.State != ClassChoiceState.Active
            || parent.Capacity is null || parent.Capacity.ExcessCount > 0
            || !parent.ContributingAnswerIds.Contains(featId, StringComparer.Ordinal)
            || !RevalidateClassChoices(facts).Any(candidate =>
                ReferenceEquals(candidate.Choice, choice) && candidate.State == ClassChoiceState.Unverified)
            || !_pack.Elements.TryGetValue(featId, out var element)
            || element.Property<FeatDefinitionProperty>()?.AbilityIncrease is not { } numeric
            || numeric.Id != childDecisionId
            || increases.Any(increase => increase is null
                || !numeric.AbilityIds.Contains(increase.AbilityElementId, StringComparer.Ordinal))
            || increases.Select(increase => increase.AbilityElementId).Distinct(StringComparer.Ordinal).Count() != increases.Count
            || !numeric.Options.Any(option => option.Count == increases.Count
                && increases.All(increase => increase.Amount == option.Amount)))
        {
            throw new ArgumentException("The selected numeric feat decision is invalid or inactive.");
        }

        var replacement = new FighterAdvancementFacts.AbilityIncreaseDecision(
            choice.EntryId, choice.GrantPath, choice.DecisionId, featId, childDecisionId,
            Array.AsReadOnly(increases.ToArray()));
        var retained = facts.AbilityIncreases!.ToList();
        var existingIndex = retained.FindIndex(existing =>
            existing.EntryId == choice.EntryId
            && existing.GrantPath.SequenceEqual(choice.GrantPath, StringComparer.Ordinal)
            && existing.DecisionId == choice.DecisionId
            && existing.FeatElementId == featId
            && existing.ChildDecisionId == childDecisionId);
        if (existingIndex < 0)
        {
            retained.Add(replacement);
        }
        else
        {
            retained[existingIndex] = replacement;
        }
        var result = facts.With(abilityIncreases: retained);
        ValidateVersion(result);
        return result;
    }

    private void ValidateVersion(FighterAdvancementFacts facts)
    {
        facts.ValidateStructure();
        var exactMigratedFacts = facts.Version == 5 && _pack.Version == "1.3.0"
            && _pack.RawPackSha256 == FighterMigrationBaseline.TargetPackDigest;
        if (!facts.MatchesPinnedFactVersion(_factVersion) && !exactMigratedFacts)
        {
            throw new InvalidSavedBuildCompositionException(
                "The Fighter lifecycle cannot process facts from another content version.");
        }

        if (_factVersion == 2)
        {
            FighterAdvancementReferenceValidator.ValidateSuccessorNumericReferences(_pack, _advancement, facts);
        }
    }

    private void ValidateClassChoices(FighterAdvancementFacts facts)
    {
        foreach (var choice in facts.ClassChoices)
        {
            if (ChoiceClassLevel(choice) is null)
            {
                throw new InvalidSavedBuildCompositionException(
                    "The saved D&D Fighter class Choice does not reference a pinned decision.");
            }
        }
    }

    private int? ChoiceClassLevel(FighterAdvancementFacts.ClassChoice choice)
    {
        if (FighterAdvancementReferenceValidator.RootMasteryRule(_pack, choice) is not null)
        {
            return 1;
        }

        if (choice.GrantPath.Count == 2
            && choice.GrantPath[0] == _fighterElementId
            && TryReadLevel(choice.GrantPath[1], "class-level:", out var classLevel))
        {
            var declaration = _advancement.ClassLevels.SingleOrDefault(level => level.Level == classLevel);
            return declaration is not null
                && (choice.DecisionId == "subclass" && declaration.SubclassChoice is not null
                    || choice.DecisionId == "advancement" && declaration.AdvancementChoice is not null)
                ? classLevel
                : null;
        }

        if (choice.GrantPath.Count == 3
            && choice.GrantPath[0] == _fighterElementId
            && _advancement.Subclasses.Any(subclass => subclass.Id == choice.GrantPath[1])
            && TryReadLevel(choice.GrantPath[2], "subclass-level:", out var subclassLevel))
        {
            var subclass = _advancement.Subclasses.Single(candidate => candidate.Id == choice.GrantPath[1]);
            var declaration = subclass.Levels.SingleOrDefault(level => level.Level == subclassLevel);
            return declaration?.Choice?.Type == choice.DecisionId ? subclassLevel : null;
        }

        return null;
    }

    private static string? RequiredSubclass(FighterAdvancementFacts.ClassChoice choice)
    {
        return choice.GrantPath.Count == 3
                && choice.GrantPath[0] == _fighterElementId
                ? choice.GrantPath[1]
                : null;
    }

    private static bool TryReadLevel(string value, string prefix, out int level)
    {
        level = 0;
        return value.StartsWith(prefix, StringComparison.Ordinal)
            && int.TryParse(value.AsSpan(prefix.Length), out level)
            && level is >= 1 and <= 20;
    }

    private static bool TryReadCanonicalLevel(string value, string prefix, out int level)
    {
        level = 0;
        if (!value.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var digits = value.AsSpan(prefix.Length);
        return int.TryParse(digits, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out level)
            && level is >= 1 and <= 20
            && StringComparer.Ordinal.Equals(
                digits.ToString(),
                level.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private static FighterAdvancementFacts.HitPointGain CreateGain(
        string entryId,
        int classLevel,
        FighterAdvancementFacts.HitPointGainRole role,
        FighterAdvancementFacts.HitPointGainMethod method,
        int rawInput,
        int? constitutionModifier)
    {
        ValidateModifier(constitutionModifier);
        return new(
            Guid.NewGuid().ToString("D"),
            entryId,
            classLevel,
            role,
            method,
            rawInput,
            constitutionModifier is null
                ? FighterAdvancementFacts.HitPointGainState.Pending
                : FighterAdvancementFacts.HitPointGainState.Accepted,
            constitutionModifier,
            constitutionModifier is null ? null : AcceptedBase(method, rawInput, constitutionModifier.Value));
    }

    private static int AcceptedBase(
        FighterAdvancementFacts.HitPointGainMethod method,
        int rawInput,
        int constitutionModifier)
    {
        var adjusted = (long)rawInput + constitutionModifier;
        var accepted = method is FighterAdvancementFacts.HitPointGainMethod.ApplicationRoll
            or FighterAdvancementFacts.HitPointGainMethod.PhysicalRoll
            ? Math.Max(1L, adjusted)
            : adjusted;
        return checked((int)accepted);
    }

    private static void ValidateModifier(int? modifier)
    {
        if (modifier is < -5 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(modifier),
                "A resolved Constitution modifier must be from -5 through +10.");
        }
    }

    /// <summary>Describes a newly selected later-level fixed gain.</summary>
    public sealed record FixedGainIntent(
        int ClassLevel,
        FighterAdvancementFacts.HitPointGainMethod Method);

    /// <summary>Describes a fixed gain or explicitly supplied raw roll for one attained class level.</summary>
    public sealed record HitPointGainIntent(
        int ClassLevel,
        FighterAdvancementFacts.HitPointGainMethod Method,
        int? RawInput = null);

    /// <summary>Describes whether a retained answer currently contributes as an available choice.</summary>
    public enum ClassChoiceState
    {
        /// <summary>The pinned decision is available and complete qualification context confirms the answer.</summary>
        Active,

        /// <summary>The granting class level is temporarily unavailable.</summary>
        Dormant,

        /// <summary>The reference conflicts with the pinned declaration, independent of availability.</summary>
        Invalid,

        /// <summary>The decision is available but this projection lacks context to establish current eligibility.</summary>
        Unverified
    }

    /// <summary>Describes the declared and retained count for one known Selection opportunity.</summary>
    public sealed record SelectionCapacityProjection(
        int DeclaredCount,
        int RecordedCount,
        int RemainingCount,
        int ExcessCount);

    /// <summary>Projects a retained class answer without deleting or rewriting its intent.</summary>
    public sealed record ClassChoiceProjection(
        FighterAdvancementFacts.ClassChoice Choice,
        ClassChoiceState State,
        IReadOnlyList<string> Reasons,
        SelectionCapacityProjection? Capacity,
        IReadOnlyList<string> ContributingAnswerIds);

    /// <summary>Projects one accepted or pending gain and whether its level currently contributes.</summary>
    public sealed record HitPointGainProjection(
        FighterAdvancementFacts.HitPointGain Gain,
        bool IsActive,
        int? CurrentConstitutionAdjustment,
        int? CurrentContribution);

    /// <summary>Projects current Fighter level and fixed Hit Point contributions.</summary>
    public sealed record HitPointProjection(
        int CharacterLevel,
        int? MaximumHitPoints,
        bool ConstitutionResolved,
        IReadOnlyList<HitPointGainProjection> Gains)
    {
        internal (int? Adjustment, int? Contribution)? MigrationBaseline { get; init; }
    }

    /// <summary>An automatic feature and the first Fighter level that grants it.</summary>
    public sealed record FighterProgressionGrant(string ElementId, int GrantingClassLevel);

    /// <summary>Active Fighter-specific counts and automatic grants from one exact pinned progression.</summary>
    public sealed record FighterProgressionProjection(
        string EntryId,
        int ClassLevel,
        int WeaponMasteryChoices,
        int SecondWindUses,
        int? ActionSurgeUses,
        int? ExtraAttackCount,
        int? IndomitableUses,
        IReadOnlyList<FighterProgressionGrant> Grants);
}

using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.Core.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Applies explicit Fighter-level edits to durable DND advancement facts and projects fixed Hit Points.
/// </summary>
public sealed class FighterAdvancementLifecycle
{
    private const string FighterElementId = "srd521:class:fighter";
    private readonly ContentPack _pack;
    private readonly FighterAdvancementProperty _advancement;

    /// <summary>
    /// Creates the lifecycle for one validated, pinned Fighter declaration.
    /// </summary>
    public FighterAdvancementLifecycle(ContentPack pack, FighterAdvancementProperty advancement)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(advancement);
        if (!pack.Elements.TryGetValue(FighterElementId, out var fighter)
            || fighter.Property<FighterAdvancementProperty>() is not { } pinned
            || !pinned.HasSameDeclarationAs(advancement)
            || pack.PackId != "srd-5.2.1-f05"
            || pack.Version != "1.0.0")
        {
            throw new InvalidOperationException("The Fighter advancement lifecycle requires the exact pinned F05 declaration.");
        }

        _pack = pack;
        _advancement = pinned;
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
        facts.ValidateStructure();
        ValidateModifier(currentConstitutionModifier);
        if (entryId == Guid.Empty || string.IsNullOrWhiteSpace(grantOccurrence) || facts.Entries.Count != 0)
        {
            throw new ArgumentException("A new Fighter entry requires an unused identity and grant occurrence.");
        }

        var id = entryId.ToString("D");
        var entry = new FighterAdvancementFacts.ClassEntry(id, FighterElementId, grantOccurrence, 0, 1, true);
        var startingGain = CreateGain(id, 1, FighterAdvancementFacts.HitPointGainRole.PrimaryStarting,
            FighterAdvancementFacts.HitPointGainMethod.Starting, _advancement.HitPointDie, currentConstitutionModifier);
        var result = new FighterAdvancementFacts(1, [entry], facts.ClassChoices, [startingGain]);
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
        facts.ValidateStructure();
        ValidateModifier(currentConstitutionModifier);
        if (targetClassLevel is < 1 or > 20)
        {
            throw new ArgumentOutOfRangeException(nameof(targetClassLevel), "Fighter Class Level must be from 1 through 20.");
        }

        var entry = facts.Entries.SingleOrDefault(candidate => candidate.EntryId == entryId)
            ?? throw new ArgumentException("The Fighter entry is unavailable.", nameof(entryId));
        if (!entry.Active || entry.ClassElementId != FighterElementId)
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
                AcceptedBase = checked(gain.RawInput + currentConstitutionModifier.Value)
            };
        }).ToArray();

        var result = new FighterAdvancementFacts(1, entries, facts.ClassChoices, resolvedGains);
        result.ValidateStructure();
        ValidateClassChoices(result);
        return result;
    }

    /// <summary>
    /// Revalidates retained class answers against the exact pinned decision declarations and current level.
    /// </summary>
    public IReadOnlyList<ClassChoiceProjection> RevalidateClassChoices(FighterAdvancementFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        facts.ValidateStructure();
        ValidateClassChoices(facts);
        var entries = facts.Entries.ToDictionary(entry => entry.EntryId, StringComparer.Ordinal);
        return Array.AsReadOnly(facts.ClassChoices.Select(choice =>
        {
            var requiredLevel = ChoiceClassLevel(choice);
            var requiredSubclass = RequiredSubclass(choice);
            var selectedSubclass = requiredSubclass is null
                || facts.ClassChoices.Any(candidate =>
                    candidate.EntryId == choice.EntryId
                    && candidate.DecisionId == "subclass"
                    && candidate.GrantPath.SequenceEqual(
                        [FighterElementId, $"class-level:{_advancement.Subclasses.Single(subclass => subclass.Id == requiredSubclass).Level}"],
                        StringComparer.Ordinal)
                    && candidate.Answers.Contains(requiredSubclass, StringComparer.Ordinal));
            var available = requiredLevel is not null
                && entries.TryGetValue(choice.EntryId, out var entry)
                && entry.Active
                && requiredLevel.Value <= entry.ClassLevel
                && selectedSubclass;
            var valid = IsChoiceAnswerValid(choice);
            var state = !available
                ? ClassChoiceState.Dormant
                : valid ? ClassChoiceState.Active : ClassChoiceState.Invalid;
            return new ClassChoiceProjection(choice, state,
                state switch
                {
                    ClassChoiceState.Active => [],
                    ClassChoiceState.Dormant => ["The granting class level is not currently active."],
                    _ => ["The retained answer is not valid for the pinned decision."]
                });
        }).ToArray());
    }

    /// <summary>
    /// Projects maximum Hit Points and per-gain current adjustments without changing persisted facts.
    /// </summary>
    public HitPointProjection ProjectHitPoints(
        FighterAdvancementFacts facts,
        int? currentConstitutionModifier)
    {
        ArgumentNullException.ThrowIfNull(facts);
        facts.ValidateStructure();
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
        var resolved = currentConstitutionModifier is not null
            && activeEntries.Length > 0
            && activeGains.All(gain => gain.Gain.State == FighterAdvancementFacts.HitPointGainState.Accepted);
        int? maximum = resolved
            ? Math.Max(1, activeGains.Sum(gain => gain.CurrentContribution!.Value))
            : null;
        return new HitPointProjection(activeEntries.Sum(entry => entry.ClassLevel), maximum,
            currentConstitutionModifier is not null, Array.AsReadOnly(gainProjections));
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
        if (choice.GrantPath.Count == 2
            && choice.GrantPath[0] == FighterElementId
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
            && choice.GrantPath[0] == FighterElementId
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
        => choice.GrantPath.Count == 3
            && choice.GrantPath[0] == FighterElementId
            ? choice.GrantPath[1]
            : null;

    private bool IsChoiceAnswerValid(FighterAdvancementFacts.ClassChoice choice)
    {
        if (choice.GrantPath.Count == 2
            && TryReadLevel(choice.GrantPath[1], "class-level:", out var classLevel)
            && choice.DecisionId == "subclass")
        {
            var declaredSubclass = _advancement.ClassLevels.Single(level => level.Level == classLevel).SubclassChoice;
            return declaredSubclass is not null && choice.Answers.Count == 1
                && choice.Answers[0] == declaredSubclass && _pack.Elements.ContainsKey(declaredSubclass);
        }

        if (choice.GrantPath.Count == 3
            && TryReadLevel(choice.GrantPath[2], "subclass-level:", out var subclassLevel))
        {
            var subclass = _advancement.Subclasses.Single(candidate => candidate.Id == choice.GrantPath[1]);
            var declaredChoice = subclass.Levels.Single(level => level.Level == subclassLevel).Choice;
            return declaredChoice is not null
                && choice.Answers.Count == declaredChoice.Count
                && choice.Answers.All(answer => _pack.Elements.TryGetValue(answer, out var element)
                    && element.Type == declaredChoice.Type);
        }

        return choice.DecisionId == "advancement"
            && choice.Answers.All(answer => _pack.Elements.TryGetValue(answer, out var element)
                && element.Type == "feat");
    }

    private static bool TryReadLevel(string value, string prefix, out int level)
    {
        level = 0;
        return value.StartsWith(prefix, StringComparison.Ordinal)
            && int.TryParse(value.AsSpan(prefix.Length), out level)
            && level is >= 1 and <= 20;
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
            constitutionModifier is null ? null : checked(rawInput + constitutionModifier.Value));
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

    /// <summary>Describes whether a retained answer currently contributes as an available choice.</summary>
    public enum ClassChoiceState
    {
        /// <summary>The pinned decision is available and the answer remains supported.</summary>
        Active,

        /// <summary>The granting class level is temporarily unavailable.</summary>
        Dormant,

        /// <summary>The decision is available but the answer is no longer valid for its pinned declaration.</summary>
        Invalid
    }

    /// <summary>Projects a retained class answer without deleting or rewriting its intent.</summary>
    public sealed record ClassChoiceProjection(
        FighterAdvancementFacts.ClassChoice Choice,
        ClassChoiceState State,
        IReadOnlyList<string> Reasons);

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
        IReadOnlyList<HitPointGainProjection> Gains);
}

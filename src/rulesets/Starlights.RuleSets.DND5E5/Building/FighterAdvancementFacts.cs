using System.Text.Json;
using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Versioned, DND-owned advancement facts persisted separately from recalculable Character views.
/// </summary>
public sealed record FighterAdvancementFacts : IJsonOnSerializing
{
    /// <summary>
    /// Creates an immutable snapshot of the versioned Fighter advancement facts.
    /// </summary>
    public FighterAdvancementFacts(
        int version,
        IReadOnlyList<ClassEntry> entries,
        IReadOnlyList<ClassChoice> classChoices,
        IReadOnlyList<HitPointGain> hitPointGains)
        : this(version, entries, classChoices, hitPointGains, null)
    {
    }

    /// <summary>
    /// Creates a versioned snapshot including retained numeric feat decisions.
    /// </summary>
    [JsonConstructor]
    public FighterAdvancementFacts(
        int version,
        IReadOnlyList<ClassEntry> entries,
        IReadOnlyList<ClassChoice> classChoices,
        IReadOnlyList<HitPointGain> hitPointGains,
        IReadOnlyList<AbilityIncreaseDecision>? abilityIncreases = null)
    {
        Version = version;
        SourceVersion = version;
        Entries = entries is null ? null! : Array.AsReadOnly(entries.ToArray());
        ClassChoices = classChoices is null ? null! : Array.AsReadOnly(classChoices.Select(choice =>
            choice is null ? null! : choice with
            {
                GrantPath = choice.GrantPath is null ? null! : Array.AsReadOnly(choice.GrantPath.ToArray()),
                Answers = choice.Answers is null ? null! : Array.AsReadOnly(choice.Answers.ToArray())
            }).ToArray());
        HitPointGains = hitPointGains is null ? null! : Array.AsReadOnly(hitPointGains.ToArray());
        AbilityIncreases = abilityIncreases is null ? null : Array.AsReadOnly(abilityIncreases.Select(decision =>
            decision is null ? null! : decision with
            {
                GrantPath = decision.GrantPath is null ? null! : Array.AsReadOnly(decision.GrantPath.ToArray()),
                Increases = decision.Increases is null ? null! : Array.AsReadOnly(decision.Increases.ToArray())
            }).ToArray());
    }

    /// <summary>Gets the persisted schema version.</summary>
    public int Version { get; }

    /// <summary>
    /// Gets the serialized predecessor version while an exact legacy payload is being validated.
    /// This transient value is not serialized and is reset to the current version on a subsequent read.
    /// </summary>
    [JsonIgnore]
    internal int SourceVersion { get; private init; }

    [JsonIgnore]
    internal FighterMigrationBaseline? MigrationBaseline { get; private init; }

    /// <summary>Gets class-entry identities and their current active levels.</summary>
    public IReadOnlyList<ClassEntry> Entries { get; }

    /// <summary>Gets retained class-specific answers keyed by entry, grant path and decision.</summary>
    public IReadOnlyList<ClassChoice> ClassChoices { get; }

    /// <summary>Gets immutable starting and class-level Hit Point gain intent and history.</summary>
    public IReadOnlyList<HitPointGain> HitPointGains { get; }

    /// <summary>Gets retained numeric feat intent, absent in version 1.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<AbilityIncreaseDecision>? AbilityIncreases { get; }

    /// <summary>Creates a new, empty version-1 advancement record.</summary>
    public static FighterAdvancementFacts Empty => new(1, [], [], []);

    /// <summary>Creates new, empty version-2 advancement facts for the successor binding.</summary>
    public static FighterAdvancementFacts EmptySuccessor => new(2, [], [], [], []);

    internal FighterAdvancementFacts With(
        IReadOnlyList<ClassEntry>? entries = null,
        IReadOnlyList<ClassChoice>? classChoices = null,
        IReadOnlyList<HitPointGain>? hitPointGains = null,
        IReadOnlyList<AbilityIncreaseDecision>? abilityIncreases = null)
    {
        return new FighterAdvancementFacts(Version, entries ?? Entries, classChoices ?? ClassChoices,
            hitPointGains ?? HitPointGains, abilityIncreases ?? AbilityIncreases)
        {
            MigrationBaseline = MigrationBaseline
        };
    }

    internal static FighterAdvancementFacts CreateMigrated(
        IReadOnlyList<ClassEntry> entries,
        IReadOnlyList<ClassChoice> classChoices,
        IReadOnlyList<HitPointGain> hitPointGains,
        IReadOnlyList<AbilityIncreaseDecision> abilityIncreases,
        FighterMigrationBaseline migrationBaseline)
    {
        var result = new FighterAdvancementFacts(5, entries, classChoices, hitPointGains, abilityIncreases)
        {
            MigrationBaseline = migrationBaseline
        };
        result.ValidateStructure();
        return result;
    }

    internal FighterAdvancementFacts ResolveMigrationBaseline(
        FighterMigrationResolution resolution, EditAcceptanceCandidate candidate)
    {
        if (Version != 5 || MigrationBaseline is null)
        {
            throw Invalid();
        }

        ValidateStructure();
        if (!Entries[0].Active)
        {
            throw Invalid();
        }

        var result = this with { MigrationBaseline = MigrationBaseline.Resolve(resolution, candidate) };
        result.ValidateStructure();
        return result;
    }

    void IJsonOnSerializing.OnSerializing()
    {
        if (Version == 5)
        {
            throw new InvalidSavedBuildCompositionException(
                "Fighter migration advancement facts are not yet supported for persistence.");
        }
    }

    /// <summary>Maps a structurally valid legacy payload to the current DND advancement schema.</summary>
    internal FighterAdvancementFacts UpcastPersisted()
    {
        ValidateStructure();
        if (Version == 5)
        {
            throw new InvalidSavedBuildCompositionException(
                "Fighter migration advancement facts are not yet supported for persistence.");
        }

        if (Version == 4)
        {
            return this;
        }

        var sourceVersion = Version;
        return new FighterAdvancementFacts(4, Entries, ClassChoices, HitPointGains,
            AbilityIncreases ?? Array.Empty<AbilityIncreaseDecision>())
        {
            SourceVersion = sourceVersion
        };
    }

    /// <summary>Creates current-version facts for a new authoritative DND edit.</summary>
    internal FighterAdvancementFacts UpgradeForWrite()
    {
        if (Version == 5)
        {
            ValidateStructure();
            return this;
        }

        var current = UpcastPersisted();
        return current with { SourceVersion = 4 };
    }

    /// <summary>Returns whether this facts payload is valid for the exact pinned predecessor mapping.</summary>
    internal bool MatchesPinnedFactVersion(int expectedVersion)
    {
        return Version == expectedVersion
                || Version == 4
                    && (SourceVersion is 3 or 4 || SourceVersion == expectedVersion);
    }

    /// <summary>
    /// Validates schema and cross-record invariants that do not require the pinned content pack.
    /// </summary>
    public void ValidateStructure()
    {
        if (Version is not (1 or 2 or 3 or 4 or 5) || Entries is null || ClassChoices is null || HitPointGains is null
            || (Version == 1 && AbilityIncreases is not null)
            || (Version is 2 or 3 or 4 or 5 && AbilityIncreases is null)
            || (Version == 5 ? MigrationBaseline is null : MigrationBaseline is not null))
        {
            throw Invalid();
        }

        MigrationBaseline?.Validate();
        if (Version == 5
            && (Entries.Count != 1
                || Entries[0] is null
                || Entries[0].EntryId != MigrationBaseline!.EntryId.ToString("D")
                || Entries[0].ClassElementId != "srd521:class:fighter"
                || Entries[0].GrantOccurrence != "srd521:character:default/class"
                || Entries[0].Order != 0))
        {
            throw Invalid();
        }

        var entryIds = new HashSet<Guid>();
        var grantOccurrences = new HashSet<string>(StringComparer.Ordinal);
        var orders = new HashSet<int>();
        foreach (var entry in Entries)
        {
            if (entry is null
                || !TryReadStableIdentity(entry.EntryId, out var entryId)
                || string.IsNullOrWhiteSpace(entry.ClassElementId)
                || string.IsNullOrWhiteSpace(entry.GrantOccurrence)
                || entry.Order < 0
                || entry.ClassLevel is < 1 or > 20
                || !entryIds.Add(entryId)
                || !grantOccurrences.Add(entry.GrantOccurrence)
                || !orders.Add(entry.Order))
            {
                throw Invalid();
            }
        }

        if (Entries.Count(entry => entry.Active) > 1)
        {
            throw Invalid();
        }

        foreach (var choice in ClassChoices)
        {
            if (choice is null
                || !TryReadStableIdentity(choice.EntryId, out var choiceEntryId)
                || !entryIds.Contains(choiceEntryId)
                || string.IsNullOrWhiteSpace(choice.DecisionId)
                || choice.GrantPath is null
                || choice.GrantPath.Count == 0
                || choice.GrantPath.Any(string.IsNullOrWhiteSpace)
                || choice.Answers is null
                || (choice.Answers.Count == 0 && !IsEmptyMigratedRootMastery(choice))
                || choice.Answers.Any(string.IsNullOrWhiteSpace)
                || choice.Answers.Distinct(StringComparer.Ordinal).Count() != choice.Answers.Count)
            {
                throw Invalid();
            }
        }

        for (var index = 0; index < ClassChoices.Count; index++)
        {
            var current = ClassChoices[index];
            var currentEntryId = Guid.Parse(current.EntryId);
            if (ClassChoices.Skip(index + 1).Any(other =>
                    Guid.Parse(other.EntryId) == currentEntryId
                    && other.DecisionId == current.DecisionId
                    && other.GrantPath.SequenceEqual(current.GrantPath, StringComparer.Ordinal)))
            {
                throw Invalid();
            }
        }

        if (AbilityIncreases is not null)
        {
            for (var index = 0; index < AbilityIncreases.Count; index++)
            {
                var decision = AbilityIncreases[index];
                if (decision is null
                    || !TryReadStableIdentity(decision.EntryId, out var decisionEntryId)
                    || !entryIds.Contains(decisionEntryId)
                    || decision.GrantPath is null || decision.GrantPath.Count == 0
                    || decision.GrantPath.Any(string.IsNullOrWhiteSpace)
                    || string.IsNullOrWhiteSpace(decision.DecisionId)
                    || string.IsNullOrWhiteSpace(decision.FeatElementId)
                    || string.IsNullOrWhiteSpace(decision.ChildDecisionId)
                    || decision.Increases is null || decision.Increases.Count is < 1 or > 2
                    || decision.Increases.Any(increase => increase is null
                        || string.IsNullOrWhiteSpace(increase.AbilityElementId)
                        || increase.Amount is < 1 or > 2)
                    || decision.Increases.Select(increase => increase.AbilityElementId)
                        .Distinct(StringComparer.Ordinal).Count() != decision.Increases.Count
                    || (decision.Increases.Count == 2 && decision.Increases.Any(increase => increase.Amount != 1))
                    || AbilityIncreases.Skip(index + 1).Any(other => other is not null
                        && other.EntryId == decision.EntryId
                        && other.GrantPath is not null
                        && other.GrantPath.SequenceEqual(decision.GrantPath, StringComparer.Ordinal)
                        && other.DecisionId == decision.DecisionId
                        && other.FeatElementId == decision.FeatElementId
                        && other.ChildDecisionId == decision.ChildDecisionId))
                {
                    throw Invalid();
                }
            }
        }

        var gainIds = new HashSet<Guid>();
        var gainKeys = new HashSet<(Guid EntryId, int ClassLevel)>();
        var correctionOperationIds = new HashSet<Guid>();
        foreach (var gain in HitPointGains)
        {
            if (gain is null
                || !TryReadStableIdentity(gain.GainId, out var gainId)
                || !TryReadStableIdentity(gain.EntryId, out var gainEntryId)
                || !entryIds.Contains(gainEntryId)
                || gain.ClassLevel is < 1 or > 20
                || (Version < 4 && gain.LastCorrectionOperationId is not null)
                || (gain.LastCorrectionOperationId is not null
                    && (gain.Role != HitPointGainRole.ClassLevelGain || gain.ClassLevel < 2))
                || (gain.LastCorrectionOperationId is { } correctionOperationId
                    && (correctionOperationId == Guid.Empty || !correctionOperationIds.Add(correctionOperationId))))
            {
                throw Invalid();
            }

            if (!gainIds.Add(gainId) || !gainKeys.Add((gainEntryId, gain.ClassLevel)))
            {
                throw Invalid();
            }

            var validStartingGain = gain.ClassLevel == 1
                && gain.Role == HitPointGainRole.PrimaryStarting
                && gain.Method == HitPointGainMethod.Starting
                && gain.RawInput == 10;
            var validClassLevelGain = gain.ClassLevel is >= 2 and <= 20
                && gain.Role == HitPointGainRole.ClassLevelGain
                && (gain.Method == HitPointGainMethod.Fixed && gain.RawInput == 6
                    || Version >= 3
                    && gain.Method is HitPointGainMethod.ApplicationRoll or HitPointGainMethod.PhysicalRoll
                    && gain.RawInput is >= 1 and <= 10);
            var legalGain = validStartingGain || validClassLevelGain;
            var accepted = legalGain
                && gain.State == HitPointGainState.Accepted
                && gain.ConstitutionModifierAtGain is not null
                && gain.ConstitutionModifierAtGain is >= -5 and <= 10
                && gain.AcceptedBase is not null
                && HasExpectedAcceptedBase(gain);
            var pending = gain.State == HitPointGainState.Pending
                && gain.ConstitutionModifierAtGain is null
                && gain.AcceptedBase is null;
            if (!legalGain || (!accepted && !pending))
            {
                throw Invalid();
            }
        }

        foreach (var entry in Entries)
        {
            var entryId = Guid.Parse(entry.EntryId);
            var entryGains = HitPointGains.Where(gain => Guid.Parse(gain.EntryId) == entryId).ToArray();
            if ((Version == 5
                    ? entryGains.Any(gain => gain.ClassLevel == 1)
                    : entryGains.Count(gain => gain.ClassLevel == 1 && gain.Role == HitPointGainRole.PrimaryStarting) != 1)
                || Enumerable.Range(2, Math.Max(entry.ClassLevel, entryGains.Select(gain => gain.ClassLevel)
                        .DefaultIfEmpty(1).Max()) - 1)
                    .Any(level => entryGains.Count(gain => gain.ClassLevel == level) != 1))
            {
                throw Invalid();
            }
        }
    }

    private bool IsEmptyMigratedRootMastery(ClassChoice choice)
    {
        return Version == 5
            && MigrationBaseline is not null
            && choice.EntryId == MigrationBaseline.EntryId.ToString("D")
            && choice.DecisionId == "masteries"
            && choice.GrantPath.SequenceEqual(
                ["srd521:character:default/class", "srd521:class:fighter"], StringComparer.Ordinal);
    }

    private static bool TryReadStableIdentity(string? value, out Guid identity)
    {
        if (!Guid.TryParseExact(value, "D", out identity)
            || identity == Guid.Empty
            || !string.Equals(identity.ToString("D"), value, StringComparison.Ordinal))
        {
            identity = default;
            return false;
        }

        return true;
    }

    private static bool HasExpectedAcceptedBase(HitPointGain gain)
    {
        var expected = (long)gain.RawInput + gain.ConstitutionModifierAtGain!.Value;
        if (expected is < int.MinValue or > int.MaxValue)
        {
            return false;
        }

        var accepted = gain.Method is HitPointGainMethod.ApplicationRoll or HitPointGainMethod.PhysicalRoll
            ? Math.Max(1L, expected)
            : expected;
        return gain.AcceptedBase == accepted;
    }

    /// <summary>Describes one ordered class occurrence.</summary>
    public sealed record ClassEntry(
        string EntryId,
        string ClassElementId,
        string GrantOccurrence,
        int Order,
        int ClassLevel,
        bool Active);

    /// <summary>Describes one retained answer to a class-granted decision.</summary>
    public sealed record ClassChoice(
        string EntryId,
        IReadOnlyList<string> GrantPath,
        string DecisionId,
        IReadOnlyList<string> Answers);

    /// <summary>Identifies one retained numeric child of an actual feat occurrence.</summary>
    public sealed record AbilityIncreaseDecision(
        string EntryId,
        IReadOnlyList<string> GrantPath,
        string DecisionId,
        string FeatElementId,
        string ChildDecisionId,
        IReadOnlyList<AbilityIncrease> Increases);

    /// <summary>Records a requested increase to a pinned Ability Element.</summary>
    public sealed record AbilityIncrease(string AbilityElementId, int Amount);

    /// <summary>Describes one immutable gain intent and, once accepted, its historical result.</summary>
    public sealed record HitPointGain(
        string GainId,
        string EntryId,
        int ClassLevel,
        HitPointGainRole Role,
        HitPointGainMethod Method,
        int RawInput,
        HitPointGainState State,
        int? ConstitutionModifierAtGain,
        int? AcceptedBase)
    {
        /// <summary>Gets the most recently accepted correction operation while its receipt is retained.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Guid? LastCorrectionOperationId { get; init; }
    }

    /// <summary>Identifies the distinct level-one grant and later class-level gain roles.</summary>
    [JsonConverter(typeof(HitPointGainRoleJsonConverter))]
    public enum HitPointGainRole
    {
        /// <summary>The primary class's distinct level-one starting gain.</summary>
        PrimaryStarting,

        /// <summary>A later class-level gain.</summary>
        ClassLevelGain
    }

    /// <summary>Identifies the selected gain method.</summary>
    [JsonConverter(typeof(HitPointGainMethodJsonConverter))]
    public enum HitPointGainMethod
    {
        /// <summary>The automatic level-one starting grant.</summary>
        Starting,

        /// <summary>The selected fixed gain for a later class level.</summary>
        Fixed,

        /// <summary>A raw die result generated by the application during an explicit accepted operation.</summary>
        ApplicationRoll,

        /// <summary>A raw die result reported by the player from a physical roll.</summary>
        PhysicalRoll
    }

    /// <summary>Identifies whether the gain has real accepted Constitution evidence.</summary>
    [JsonConverter(typeof(HitPointGainStateJsonConverter))]
    public enum HitPointGainState
    {
        /// <summary>Intent is retained but no gain-time modifier or base is fabricated.</summary>
        Pending,

        /// <summary>Gain-time modifier and accepted base are durable facts.</summary>
        Accepted
    }

    /// <summary>Serializes gain roles using the persisted kebab-case vocabulary.</summary>
    public sealed class HitPointGainRoleJsonConverter
        : JsonStringEnumConverter<HitPointGainRole>
    {
        /// <summary>Creates a strict string-only converter.</summary>
        public HitPointGainRoleJsonConverter() : base(JsonNamingPolicy.KebabCaseLower, allowIntegerValues: false)
        {
        }
    }

    /// <summary>Serializes gain methods using the persisted kebab-case vocabulary.</summary>
    public sealed class HitPointGainMethodJsonConverter
        : JsonStringEnumConverter<HitPointGainMethod>
    {
        /// <summary>Creates a strict string-only converter.</summary>
        public HitPointGainMethodJsonConverter() : base(JsonNamingPolicy.KebabCaseLower, allowIntegerValues: false)
        {
        }
    }

    /// <summary>Serializes gain states using the persisted lower-case vocabulary.</summary>
    public sealed class HitPointGainStateJsonConverter
        : JsonStringEnumConverter<HitPointGainState>
    {
        /// <summary>Creates a strict string-only converter.</summary>
        public HitPointGainStateJsonConverter() : base(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        {
        }
    }

    private static InvalidSavedBuildCompositionException Invalid()
    {
        return new("The saved D&D Fighter advancement facts are invalid.");
    }
}

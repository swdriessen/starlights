using System.Text.Json;
using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>
/// Versioned, DND-owned advancement facts persisted separately from recalculable Character views.
/// </summary>
public sealed record FighterAdvancementFacts
{
    /// <summary>
    /// Creates an immutable snapshot of the versioned Fighter advancement facts.
    /// </summary>
    [JsonConstructor]
    public FighterAdvancementFacts(
        int version,
        IReadOnlyList<ClassEntry> entries,
        IReadOnlyList<ClassChoice> classChoices,
        IReadOnlyList<HitPointGain> hitPointGains)
    {
        Version = version;
        Entries = entries is null ? null! : Array.AsReadOnly(entries.ToArray());
        ClassChoices = classChoices is null ? null! : Array.AsReadOnly(classChoices.Select(choice =>
            choice is null ? null! : choice with
            {
                GrantPath = choice.GrantPath is null ? null! : Array.AsReadOnly(choice.GrantPath.ToArray()),
                Answers = choice.Answers is null ? null! : Array.AsReadOnly(choice.Answers.ToArray())
            }).ToArray());
        HitPointGains = hitPointGains is null ? null! : Array.AsReadOnly(hitPointGains.ToArray());
    }

    /// <summary>Gets the persisted schema version.</summary>
    public int Version { get; }

    /// <summary>Gets class-entry identities and their current active levels.</summary>
    public IReadOnlyList<ClassEntry> Entries { get; }

    /// <summary>Gets retained class-specific answers keyed by entry, grant path and decision.</summary>
    public IReadOnlyList<ClassChoice> ClassChoices { get; }

    /// <summary>Gets immutable starting and class-level Hit Point gain intent and history.</summary>
    public IReadOnlyList<HitPointGain> HitPointGains { get; }

    /// <summary>Creates a new, empty version-1 advancement record.</summary>
    public static FighterAdvancementFacts Empty => new(1, [], [], []);

    /// <summary>
    /// Validates schema and cross-record invariants that do not require the pinned content pack.
    /// </summary>
    public void ValidateStructure()
    {
        if (Version != 1 || Entries is null || ClassChoices is null || HitPointGains is null)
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
                || choice.Answers.Count == 0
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

        var gainIds = new HashSet<Guid>();
        var gainKeys = new HashSet<(Guid EntryId, int ClassLevel)>();
        foreach (var gain in HitPointGains)
        {
            if (gain is null
                || !TryReadStableIdentity(gain.GainId, out var gainId)
                || !TryReadStableIdentity(gain.EntryId, out var gainEntryId)
                || !entryIds.Contains(gainEntryId)
                || gain.ClassLevel is < 1 or > 20)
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
                && gain.Method == HitPointGainMethod.Fixed
                && gain.RawInput == 6;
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
            if (entryGains.Length == 0
                || entryGains.Count(gain => gain.ClassLevel == 1 && gain.Role == HitPointGainRole.PrimaryStarting) != 1
                || Enumerable.Range(2, Math.Max(entry.ClassLevel, entryGains.Max(gain => gain.ClassLevel)) - 1)
                    .Any(level => entryGains.Count(gain => gain.ClassLevel == level) != 1))
            {
                throw Invalid();
            }
        }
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
        return expected is >= int.MinValue and <= int.MaxValue
            && gain.AcceptedBase == (int)expected;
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
        int? AcceptedBase);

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
        Fixed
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
        => new("The saved D&D Fighter advancement facts are invalid.");
}

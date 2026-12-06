using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Abilities;

namespace Starlights.RuleSets.DND5E5.Building.Migration;

// Mapped intent only: no gain, baseline, approval, resolution or composition authority.
[JsonConverter(typeof(PreparedFighterMigrationIntent.Converter))]
internal sealed class PreparedFighterMigrationIntent
{
    private const string _root = FighterMigrationArtifacts.Root;
    private const string _fighter = FighterMigrationArtifacts.Fighter;
    private const string _mastery = _root + "/class/" + _fighter + "/masteries";

    private PreparedFighterMigrationIntent(BuildFacts source, Guid entryId, FighterMigrationSourceSetState sourceSet)
    {
        Choices = new ReadOnlyDictionary<string, IReadOnlyList<string>>(source.Choices
            .Where(pair => pair.Key != _mastery).ToDictionary(pair => pair.Key,
                pair => (IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()), StringComparer.Ordinal));
        Inputs = new ReadOnlyDictionary<string, int>(source.Inputs.ToDictionary(pair => pair.Key, pair => pair.Value,
            StringComparer.Ordinal));
        Receipts = Array.AsReadOnly(source.Receipts.Select(receipt =>
            new EquipmentReceipt(receipt.SelectionId, receipt.OptionId, receipt.Gold, receipt.Items)).ToArray());
        ArmorId = source.ArmorId;
        WeaponId = source.WeaponId;
        AbilityGeneration = new(source.AbilityGeneration.Method, source.AbilityGeneration.Rolls);
        OptionOverrides = new ReadOnlyDictionary<string, bool>(source.OptionOverrides.ToDictionary(
            pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));
        SelectedSourceIds = Array.AsReadOnly((source.SourceIds ?? [FighterMigrationArtifacts.SourceId]).ToArray());
        OriginalSourceSet = sourceSet;
        Entry = new(entryId.ToString("D"), _fighter, _root + "/class", 0, 1,
            sourceSet != FighterMigrationSourceSetState.ExplicitEmpty);
        MasteryPresent = source.Choices.TryGetValue(_mastery, out var answers);
        ClassChoices = Array.AsReadOnly(MasteryPresent
            ? new[] { new FighterAdvancementFacts.ClassChoice(Entry.EntryId, [_root + "/class", _fighter], "masteries",
                Array.AsReadOnly(answers!.ToArray())) }
            : []);
    }

    internal IReadOnlyDictionary<string, IReadOnlyList<string>> Choices { get; }
    internal IReadOnlyDictionary<string, int> Inputs { get; }
    internal IReadOnlyList<EquipmentReceipt> Receipts { get; }
    internal string? ArmorId { get; }
    internal string? WeaponId { get; }
    internal AbilityGeneration AbilityGeneration { get; }
    internal IReadOnlyDictionary<string, bool> OptionOverrides { get; }
    internal IReadOnlyList<string> SelectedSourceIds { get; }
    internal FighterMigrationSourceSetState OriginalSourceSet { get; }
    internal FighterAdvancementFacts.ClassEntry Entry { get; }
    internal IReadOnlyList<FighterAdvancementFacts.ClassChoice> ClassChoices { get; }
    internal bool MasteryPresent { get; }

    internal static PreparedFighterMigrationIntent Prepare(BuildFacts source, Guid entryId)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (entryId == Guid.Empty || source.Advancement is not null || source.WieldIntents is not null
            || source.OptionOverrides.Count != 0
            || !source.Choices.TryGetValue(_root + "/class", out var answers)
            || !answers.SequenceEqual([_fighter], StringComparer.Ordinal))
        {
            throw Invalid();
        }
        var sourceSet = source.SourceIds switch
        {
            null => FighterMigrationSourceSetState.Defaulted,
            { Count: 0 } => FighterMigrationSourceSetState.ExplicitEmpty,
            { Count: 1 } when source.SourceIds[0] == FighterMigrationArtifacts.SourceId =>
                FighterMigrationSourceSetState.ExplicitSingleton,
            _ => throw Invalid()
        };
        return new(source, entryId, sourceSet);
    }

    internal BuildFacts Complete(FighterMigrationBaseline baseline)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        baseline.Validate();
        var approval = baseline.Approval;
        var present = Inputs.TryGetValue("constitution", out var constitution);
        if (baseline.EntryId.ToString("D") != Entry.EntryId || OriginalSourceSet != approval.SourceSetAtApproval
            || MasteryPresent != approval.MasteryPresentAtApproval
            || (present
                ? approval.ConstitutionAtApproval.State != FighterMigrationInputState.Present
                    || approval.ConstitutionAtApproval.Value != constitution
                : approval.ConstitutionAtApproval.State != FighterMigrationInputState.Absent)
            || (OriginalSourceSet == FighterMigrationSourceSetState.ExplicitEmpty
                ? approval.FighterContextAtApproval.State != FighterMigrationContextState.Invalid
                    || approval.FighterContextAtApproval.Reason != "candidate.source-excluded"
                : approval.FighterContextAtApproval.State != FighterMigrationContextState.Active))
        {
            throw Invalid();
        }
        var advancement = FighterAdvancementFacts.CreateMigrated([Entry], ClassChoices, [], [], baseline);
        return new(Choices, Inputs, Receipts, ArmorId, WeaponId, AbilityGeneration, OptionOverrides,
            SelectedSourceIds, advancement, []);
    }

    private static InvalidSavedBuildCompositionException Invalid()
    {
        return new("The source facts do not match Fighter migration intent or approval provenance.");
    }

    internal sealed class Converter : JsonConverter<PreparedFighterMigrationIntent>
    {
        /// <summary>
        /// Creates the rejecting converter used by the calculation-only type.
        /// </summary>
        public Converter()
        {
        }

        /// <inheritdoc />
        public override PreparedFighterMigrationIntent? Read(ref Utf8JsonReader reader, Type typeToConvert,
            JsonSerializerOptions options)
        {
            throw new JsonException("A calculation-only migration intent cannot be decoded as composition authority.");
        }

        /// <inheritdoc />
        public override void Write(Utf8JsonWriter writer, PreparedFighterMigrationIntent value,
            JsonSerializerOptions options)
        {
            throw new JsonException("A calculation-only migration intent cannot be persisted.");
        }
    }
}

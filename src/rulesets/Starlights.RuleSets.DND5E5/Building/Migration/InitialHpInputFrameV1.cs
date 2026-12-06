using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Migration;
using Starlights.RuleSets.DND5E5.Abilities;

namespace Starlights.RuleSets.DND5E5.Building.Migration;

internal static class InitialHpInputFrameV1
{
    internal const string Domain = "starlights:us04:hp-evaluation:v1";
    private static readonly UTF8Encoding _utf8 = new(false, true);

    internal static byte[] Encode(CharacterMigrationPlanningContext context, PreparedFighterMigrationIntent intent)
    {
        return Encode(context, intent.OriginalSourceSet, intent.Choices, intent.Inputs, intent.Receipts,
            intent.ArmorId, intent.WeaponId, intent.AbilityGeneration, intent.OptionOverrides, intent.SelectedSourceIds,
            [intent.Entry], intent.ClassChoices);
    }

    internal static byte[] EncodeCompleted(CharacterMigrationPlanningContext context,
        FighterMigrationSourceSetState originalSourceSet, BuildFacts facts)
    {
        facts.Advancement?.ValidateStructure();
        if (facts.Advancement is not { Version: 5 } advancement
            || advancement.AbilityIncreases is not { Count: 0 } || facts.WieldIntents is not { Count: 0 }
            || facts.SourceIds is null)
        {
            throw new InvalidSavedBuildCompositionException("The final initial-evaluation intent has unsupported fields.");
        }
        return Encode(context, originalSourceSet, facts.Choices, facts.Inputs, facts.Receipts,
            facts.ArmorId, facts.WeaponId, facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds,
            advancement.Entries, advancement.ClassChoices);
    }

    internal static string Hash(byte[] frame)
    {
        return Convert.ToHexString(SHA256.HashData(frame));
    }

    private static byte[] Encode(CharacterMigrationPlanningContext context, FighterMigrationSourceSetState sourceSet,
        IReadOnlyDictionary<string, IReadOnlyList<string>> choices, IReadOnlyDictionary<string, int> inputs,
        IReadOnlyList<EquipmentReceipt> receipts, string? armorId, string? weaponId, AbilityGeneration generation,
        IReadOnlyDictionary<string, bool> overrides, IReadOnlyList<string> sourceIds,
        IReadOnlyList<FighterAdvancementFacts.ClassEntry> entries, IReadOnlyList<FighterAdvancementFacts.ClassChoice> classChoices)
    {
        var acceptance = EditAcceptanceCandidate.Create(context.OperationId, context.Source.Revision);
        if (context.Source.CharacterId == Guid.Empty || context.Source.OwnerId == Guid.Empty
            || context.Source.RulesetId != FighterMigrationArtifacts.Pair.RulesetId
            || context.Source.Content != FighterMigrationArtifacts.SourceBinding
            || !FighterAdvancementReferenceValidator.IsSha256(context.SourceStateSha256)
            || context.SourceArtifactSha256 != FighterMigrationBaseline.SourcePackDigest
            || context.TargetArtifactSha256 != FighterMigrationBaseline.TargetPackDigest)
        {
            throw new InvalidOperationException("The canonical initial evaluation has no exact protected source binding.");
        }
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.Default, Indented = false }))
        {
            writer.WriteStartObject();
            Text(writer, "Domain", Domain);
            Tuple(writer, "Source", FighterMigrationArtifacts.SourceBinding, FighterMigrationBaseline.SourcePackDigest);
            Tuple(writer, "Target", FighterMigrationArtifacts.TargetBinding, FighterMigrationBaseline.TargetPackDigest);
            Text(writer, "PolicyVersion", FighterMigrationArtifacts.Pair.PolicyVersion);
            writer.WriteNumber("SchemaVersion", 1);
            Text(writer, "CharacterId", context.Source.CharacterId.ToString("D"));
            Text(writer, "OwnerId", context.Source.OwnerId.ToString("D"));
            Text(writer, "OperationId", acceptance.OperationId.ToString("D"));
            writer.WriteNumber("ExpectedSourceRevision", acceptance.ExpectedRevision);
            writer.WriteNumber("TentativeTargetRevision", acceptance.AcceptedRevision);
            Text(writer, "SourceStateSha256", context.SourceStateSha256);
            Text(writer, "OriginalSourceSet", sourceSet switch
            {
                FighterMigrationSourceSetState.Defaulted => "defaulted",
                FighterMigrationSourceSetState.ExplicitEmpty => "explicit-empty",
                FighterMigrationSourceSetState.ExplicitSingleton => "explicit-singleton",
                _ => throw new InvalidOperationException("Unsupported original Source state.")
            });
            Text(writer, "Stage", "awaiting-choices");
            writer.WriteStartObject("Intent");
            writer.WriteStartObject("Choices");
            foreach (var pair in choices.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                Strings(writer, pair.Key, pair.Value);
            }
            writer.WriteEndObject();
            writer.WriteStartObject("Inputs");
            foreach (var pair in inputs.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                _utf8.GetByteCount(pair.Key);
                writer.WriteNumber(pair.Key, pair.Value);
            }
            writer.WriteEndObject();
            writer.WriteStartArray("Receipts");
            foreach (var receipt in receipts)
            {
                writer.WriteStartObject();
                Text(writer, "SelectionId", receipt.SelectionId);
                Text(writer, "OptionId", receipt.OptionId);
                writer.WriteNumber("Gold", receipt.Gold);
                writer.WriteStartArray("Items");
                foreach (var item in receipt.Items)
                {
                    writer.WriteStartObject();
                    Text(writer, "Id", item.Id);
                    Text(writer, "ElementId", item.ElementId);
                    writer.WriteNumber("Quantity", item.Quantity);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            NullableText(writer, "ArmorId", armorId);
            NullableText(writer, "WeaponId", weaponId);
            writer.WriteStartObject("AbilityGeneration");
            Text(writer, "Method", generation.Method);
            writer.WriteStartArray("Rolls");
            foreach (var roll in generation.Rolls)
            {
                writer.WriteStartObject();
                writer.WriteStartArray("Dice");
                foreach (var die in roll.Dice)
                {
                    writer.WriteNumberValue(die);
                }
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteStartObject("OptionOverrides");
            foreach (var pair in overrides.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                _utf8.GetByteCount(pair.Key);
                writer.WriteBoolean(pair.Key, pair.Value);
            }
            writer.WriteEndObject();
            Strings(writer, "SelectedSourceIds", sourceIds);
            writer.WriteStartArray("Entries");
            foreach (var entry in entries)
            {
                writer.WriteStartObject();
                Text(writer, "EntryId", entry.EntryId);
                Text(writer, "ClassElementId", entry.ClassElementId);
                Text(writer, "GrantOccurrence", entry.GrantOccurrence);
                writer.WriteNumber("Order", entry.Order);
                writer.WriteNumber("ClassLevel", entry.ClassLevel);
                writer.WriteBoolean("Active", entry.Active);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteStartArray("ClassChoices");
            foreach (var choice in classChoices)
            {
                writer.WriteStartObject();
                Text(writer, "EntryId", choice.EntryId);
                Strings(writer, "GrantPath", choice.GrantPath);
                Text(writer, "DecisionId", choice.DecisionId);
                Strings(writer, "Answers", choice.Answers);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteStartArray("AbilityIncreases");
            writer.WriteEndArray();
            writer.WriteStartArray("WieldIntents");
            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteEndObject();
        }
        return stream.ToArray();
    }

    internal static void Tuple(Utf8JsonWriter writer, string name, CharacterContentBinding binding, string digest)
    {
        writer.WriteStartObject(name);
        Text(writer, "RulesetId", "DND5E5");
        Text(writer, "PackId", binding.PackId);
        Text(writer, "PackVersion", binding.PackVersion);
        Text(writer, "CharacterElementId", binding.CharacterElementId);
        Text(writer, "RawPackSha256", digest);
        writer.WriteEndObject();
    }

    private static void Text(Utf8JsonWriter writer, string name, string value)
    {
        _utf8.GetByteCount(name);
        _utf8.GetByteCount(value);
        writer.WriteString(name, value);
    }

    private static void NullableText(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(name);
        }
        else
        {
            Text(writer, name, value);
        }
    }

    private static void Strings(Utf8JsonWriter writer, string name, IReadOnlyList<string> values)
    {
        _utf8.GetByteCount(name);
        writer.WriteStartArray(name);
        foreach (var value in values)
        {
            _utf8.GetByteCount(value);
            writer.WriteStringValue(value);
        }
        writer.WriteEndArray();
    }
}

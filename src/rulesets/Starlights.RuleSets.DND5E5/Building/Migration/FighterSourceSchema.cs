using System.Text.Json;

namespace Starlights.RuleSets.DND5E5.Building.Migration;

// Location-preserving preflight, not a replacement for the production decoder/validator.
internal static class FighterSourceSchema
{
    private sealed class Failure(string reason, string pointer, string category = "source-validation-invalid") : Exception
    {
        internal FighterMigrationDiagnostic Diagnostic { get; } = new(category, reason, "Source.Composition#" + pointer);
    }

    internal static FighterMigrationDiagnostic? Check(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = Object(document.RootElement, "", ["Build", "Facts"], ["Build", "Facts"]);
            var build = Object(root["Build"], "/Build", ["Stage"], ["Stage"]);
            if (Text(build["Stage"], "/Build/Stage") != "awaiting-choices")
            {
                Invalid("/Build/Stage");
            }
            var facts = Object(root["Facts"], "/Facts",
                ["Choices", "Inputs", "Receipts", "ArmorId", "WeaponId", "AbilityGeneration", "OptionOverrides", "SourceIds", "Advancement", "WieldIntents"],
                ["Choices", "Inputs", "Receipts", "ArmorId", "WeaponId"]);
            foreach (var member in new[] { "Advancement", "WieldIntents" })
            {
                // Known malformed extensions take precedence over unknown origin
                // classification, regardless of which extension appears first.
                // Keep the production decoder's explicit-null rejection at its
                // exact field; do not report corrupt null as merely unsupported.
                if (facts.TryGetValue(member, out var extension) && extension.ValueKind == JsonValueKind.Null)
                {
                    Invalid("/Facts/" + member);
                }
            }
            foreach (var pair in Map(facts["Choices"], "/Facts/Choices"))
            {
                var path = "/Facts/Choices/" + FighterMigrationPath.Token(pair.Key);
                TextArray(pair.Value, path);
            }
            foreach (var pair in Map(facts["Inputs"], "/Facts/Inputs"))
            {
                Number(pair.Value, "/Facts/Inputs/" + FighterMigrationPath.Token(pair.Key));
            }
            NullableText(facts["ArmorId"], "/Facts/ArmorId");
            NullableText(facts["WeaponId"], "/Facts/WeaponId");
            var receipts = Array(facts["Receipts"], "/Facts/Receipts");
            for (var index = 0; index < receipts.Length; index++)
            {
                var path = "/Facts/Receipts/" + index;
                var receipt = Object(receipts[index], path, ["SelectionId", "OptionId", "Gold", "Items"],
                    ["SelectionId", "OptionId", "Gold", "Items"]);
                Text(receipt["SelectionId"], path + "/SelectionId");
                Text(receipt["OptionId"], path + "/OptionId");
                if (Number(receipt["Gold"], path + "/Gold") < 0)
                {
                    Invalid(path + "/Gold");
                }
                var items = Array(receipt["Items"], path + "/Items");
                for (var itemIndex = 0; itemIndex < items.Length; itemIndex++)
                {
                    var itemPath = path + "/Items/" + itemIndex;
                    var item = Object(items[itemIndex], itemPath, ["Id", "ElementId", "Quantity"], ["Id", "ElementId", "Quantity"]);
                    Text(item["Id"], itemPath + "/Id");
                    Text(item["ElementId"], itemPath + "/ElementId");
                    if (Number(item["Quantity"], itemPath + "/Quantity") < 1)
                    {
                        Invalid(itemPath + "/Quantity");
                    }
                }
            }
            string? unsupportedOverride = null;
            if (facts.TryGetValue("OptionOverrides", out var overrides))
            {
                foreach (var pair in Map(overrides, "/Facts/OptionOverrides"))
                {
                    var path = "/Facts/OptionOverrides/" + FighterMigrationPath.Token(pair.Key);
                    if (pair.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    {
                        Invalid(path);
                    }
                    unsupportedOverride ??= path;
                }
            }
            if (facts.TryGetValue("SourceIds", out var sources) && sources.ValueKind != JsonValueKind.Null)
            {
                TextArray(sources, "/Facts/SourceIds");
            }
            if (facts.TryGetValue("AbilityGeneration", out var generation))
            {
                Generation(generation);
            }
            // Unsupported is an origin classification, never permission to skip
            // production decoding. Validate every extension before returning any
            // unresolved origin (including overrides). These disposable decoded
            // copies are not classification facts or migration candidates.
            try
            {
                var ruleset = new Rules.Ruleset();
                var decoded = ruleset.DeserializePersistedComposition(json);
                ruleset.Validate(decoded);
            }
            catch (Exception exception) when (exception is JsonException or InvalidSavedBuildCompositionException
                or ArgumentException or InvalidOperationException)
            {
                foreach (var member in new[] { "Advancement", "WieldIntents" })
                {
                    if (facts.TryGetValue(member, out var extension))
                    {
                        ValidateExtension(document.RootElement, member, extension);
                    }
                }
                Invalid("/Facts");
            }
            foreach (var member in new[] { "Advancement", "WieldIntents" })
            {
                if (facts.ContainsKey(member))
                {
                    throw new Failure(member == "Advancement" ? "source.advancement-origin-unsupported" : "source.wield-origin-unsupported",
                        "/Facts/" + member, "source-classification-unresolved");
                }
            }
            if (unsupportedOverride is not null)
            {
                throw new Failure("source.option-override-unsupported", unsupportedOverride, "source-classification-unresolved");
            }
            return null;
        }
        catch (Failure failure)
        {
            return failure.Diagnostic;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException)
        {
            return new("source-validation-invalid", "source.payload-malformed", "Source.Composition#");
        }
    }

    private static void ValidateExtension(JsonElement root, string member, JsonElement extension)
    {
        // Isolate extension failures without rewriting their values or letting an
        // earlier valid unsupported extension hide a later corrupt one. Keep all
        // ordinary source facts; omit only the other unsupported extension in this
        // validation-only copy. The original saved document is never modified.
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var property in root.EnumerateObject())
            {
                writer.WritePropertyName(property.Name);
                if (property.Name != "Facts")
                {
                    property.Value.WriteTo(writer);
                    continue;
                }
                writer.WriteStartObject();
                foreach (var fact in property.Value.EnumerateObject())
                {
                    if (fact.Name is "Advancement" or "WieldIntents" && fact.Name != member)
                    {
                        continue;
                    }
                    fact.WriteTo(writer);
                }
                writer.WriteEndObject();
            }
            writer.WriteEndObject();
        }
        try
        {
            var ruleset = new Rules.Ruleset();
            var decoded = ruleset.DeserializePersistedComposition(System.Text.Encoding.UTF8.GetString(buffer.ToArray()));
            ruleset.Validate(decoded);
        }
        catch (JsonException exception)
        {
            // The v5 baseline codec starts its own serializer frame. Reuse that
            // exact production codec to locate a baseline failure, rather than
            // guessing which repeated EntryId/Revision member a relative path owns.
            if (member == "Advancement" && extension.ValueKind == JsonValueKind.Object
                && extension.EnumerateObject().Count(property => property.Name == "Version") == 1
                && extension.TryGetProperty("Version", out var version) && version.ValueKind == JsonValueKind.Number
                && version.TryGetInt32(out var number) && number == 5
                && extension.TryGetProperty("MigrationBaseline", out var baseline))
            {
                try
                {
                    FighterMigrationBaselineJson.Read(baseline, new JsonSerializerOptions());
                }
                catch (JsonException baselineException)
                {
                    Invalid(DecoderLocation(baseline, "/Facts/Advancement/MigrationBaseline", ["$"], baselineException.Path));
                }
                catch (InvalidSavedBuildCompositionException)
                {
                    Invalid("/Facts/Advancement/MigrationBaseline");
                }
            }
            Invalid(DecoderLocation(extension, "/Facts/" + member, ["$", "$." + member, "$.Facts." + member], exception.Path));
        }
        catch (Exception exception) when (exception is InvalidSavedBuildCompositionException or ArgumentException or InvalidOperationException)
        {
            // Structural invariants without a decoder member location belong to
            // this exact extension contract, not an invented nested field.
            Invalid("/Facts/" + member);
        }
    }

    private static string DecoderLocation(JsonElement extension, string owner, IReadOnlyList<string> decoderRoots, string? decoderPath)
    {
        if (string.IsNullOrEmpty(decoderPath) || decoderPath == "$")
        {
            return owner;
        }
        var locations = new HashSet<string>(StringComparer.Ordinal);
        Find(extension, decoderRoots, owner);
        return locations.Count == 1 ? locations.Single() : owner;

        void Find(JsonElement element, IReadOnlyList<string> jsonPaths, string pointer)
        {
            if (jsonPaths.Contains(decoderPath, StringComparer.Ordinal))
            {
                locations.Add(pointer);
            }
            if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in element.EnumerateObject())
                {
                    var suffix = property.Name.IndexOfAny(['.', ' ', '\'', '/', '"', '[', ']', '\\', '\t', '\r', '\n']) < 0
                        ? "." + property.Name : "['" + property.Name + "']";
                    var childPointer = pointer + "/" + FighterMigrationPath.Token(property.Name);
                    var childPaths = jsonPaths.Select(path => path + suffix).ToList();
                    Find(property.Value, childPaths, childPointer);
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
            {
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    var childPaths = jsonPaths.Select(path => path + "[" + index + "]").ToList();
                    Find(item, childPaths, pointer + "/" + index);
                    index++;
                }
            }
        }
    }

    private static void Generation(JsonElement element)
    {
        const string path = "/Facts/AbilityGeneration";
        var generation = Object(element, path, ["Method", "Rolls"], ["Method", "Rolls"]);
        var method = Text(generation["Method"], path + "/Method");
        if (method is not ("standard-array" or "point-buy" or "application-rolls" or "physical-dice"))
        {
            Invalid(path + "/Method");
        }
        var rolls = Array(generation["Rolls"], path + "/Rolls");
        if (rolls.Length is not (0 or 6) || method == "application-rolls" && rolls.Length != 6)
        {
            Invalid(path + "/Rolls");
        }
        for (var index = 0; index < rolls.Length; index++)
        {
            var rollPath = path + "/Rolls/" + index;
            var roll = Object(rolls[index], rollPath, ["Dice", "Total"], ["Dice"]);
            var dice = Array(roll["Dice"], rollPath + "/Dice");
            if (dice.Length != 4)
            {
                Invalid(rollPath + "/Dice");
            }
            var values = dice.Select((die, dieIndex) =>
            {
                var value = Number(die, rollPath + "/Dice/" + dieIndex);
                if (value is < 1 or > 6)
                {
                    Invalid(rollPath + "/Dice/" + dieIndex);
                }
                return value;
            }).ToArray();
            if (roll.TryGetValue("Total", out var total) && Number(total, rollPath + "/Total") != values.Sum() - values.Min())
            {
                Invalid(rollPath + "/Total");
            }
        }
    }

    private static Dictionary<string, JsonElement> Object(JsonElement element, string path,
        IReadOnlyList<string> allowed, IReadOnlyList<string> required)
    {
        var values = Map(element, path);
        foreach (var key in values.Keys)
        {
            if (!allowed.Contains(key, StringComparer.Ordinal))
            {
                Invalid(path + "/" + FighterMigrationPath.Token(key));
            }
        }
        foreach (var key in required)
        {
            if (!values.ContainsKey(key))
            {
                Invalid(path + "/" + key);
            }
        }
        return values;
    }

    private static Dictionary<string, JsonElement> Map(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            Invalid(path);
        }
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!result.TryAdd(property.Name, property.Value))
            {
                throw new Failure("source.member-duplicate", path + "/" + FighterMigrationPath.Token(property.Name));
            }
        }
        return result;
    }

    private static JsonElement[] Array(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            Invalid(path);
        }
        return element.EnumerateArray().ToArray();
    }

    private static void TextArray(JsonElement element, string path)
    {
        var values = Array(element, path);
        for (var index = 0; index < values.Length; index++)
        {
            Text(values[index], path + "/" + index);
        }
    }

    private static string Text(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(element.GetString()))
        {
            Invalid(path);
        }
        return element.GetString()!;
    }

    private static void NullableText(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Null)
        {
            Text(element, path);
        }
    }

    private static int Number(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out var value))
        {
            Invalid(path);
        }
        return element.GetInt32();
    }

    private static void Invalid(string path)
    {
        throw new Failure("source.contract-invalid", path);
    }
}

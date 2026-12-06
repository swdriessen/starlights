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
            foreach (var member in new[] { "Advancement", "WieldIntents" })
            {
                if (facts.ContainsKey(member))
                {
                    throw new Failure(member == "Advancement" ? "source.advancement-origin-unsupported" : "source.wield-origin-unsupported",
                        "/Facts/" + member, "source-classification-unresolved");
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
            if (facts.TryGetValue("OptionOverrides", out var overrides))
            {
                foreach (var pair in Map(overrides, "/Facts/OptionOverrides"))
                {
                    var path = "/Facts/OptionOverrides/" + FighterMigrationPath.Token(pair.Key);
                    if (pair.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    {
                        Invalid(path);
                    }
                    throw new Failure("source.option-override-unsupported", path, "source-classification-unresolved");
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

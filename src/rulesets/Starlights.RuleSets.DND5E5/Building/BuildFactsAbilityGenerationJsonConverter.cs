using System.Text.Json;
using System.Text.Json.Serialization;
using Starlights.RuleSets.DND5E5.Abilities;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Strictly decodes persisted DND5E5 ability-generation facts.</summary>
internal sealed class BuildFactsAbilityGenerationJsonConverter : JsonConverter<AbilityGeneration>
{
    /// <inheritdoc />
    public override bool HandleNull => true;

    /// <inheritdoc />
    public override AbilityGeneration Read(ref Utf8JsonReader reader, Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            throw new InvalidSavedBuildCompositionException(
                "The saved D&D ability generation is invalid.");
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("The saved D&D ability generation must be an object.");
        }

        using var document = JsonDocument.ParseValue(ref reader);
        var properties = document.RootElement;
        if (properties.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("The saved D&D ability generation must be an object.");
        }

        string? method = null;
        JsonElement rollsValue = default;
        var methodFound = false;
        var rollsFound = false;
        var seenProperties = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in properties.EnumerateObject())
        {
            if (!seenProperties.Add(property.Name))
            {
                throw new JsonException(
                    $"The saved D&D ability generation repeats member '{property.Name}'.");
            }

            if (string.Equals(property.Name, nameof(AbilityGeneration.Method), StringComparison.Ordinal))
            {
                methodFound = true;
                if (property.Value.ValueKind == JsonValueKind.Null)
                {
                    method = null;
                }
                else if (property.Value.ValueKind == JsonValueKind.String)
                {
                    method = property.Value.GetString();
                }
                else
                {
                    throw new JsonException("The saved D&D ability generation Method must be text.");
                }

                continue;
            }

            if (string.Equals(property.Name, nameof(AbilityGeneration.Rolls), StringComparison.Ordinal))
            {
                rollsFound = true;
                rollsValue = property.Value;
                continue;
            }

            throw new JsonException($"The saved D&D ability generation member '{property.Name}' is unsupported.");
        }

        if (!methodFound || !rollsFound)
        {
            throw new JsonException("The saved D&D ability generation is missing required data.");
        }

        if (method is not ("standard-array" or "point-buy" or "application-rolls" or "physical-dice"))
        {
            throw new InvalidSavedBuildCompositionException(
                "The saved D&D ability generation method is invalid.");
        }

        if (rollsValue.ValueKind == JsonValueKind.Null)
        {
            throw new InvalidSavedBuildCompositionException(
                "The saved D&D ability generation rolls are invalid.");
        }

        if (rollsValue.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("The saved D&D ability generation Rolls must be an array.");
        }

        var rollElements = rollsValue.EnumerateArray().ToArray();
        var rolls = new List<AbilityRoll>(rollElements.Length);
        foreach (var rollElement in rollElements)
        {
            rolls.Add(ReadRoll(rollElement, options));
        }

        if (rollElements.Length is not (0 or 6)
            || method == "application-rolls" && rollElements.Length != 6)
        {
            throw new InvalidSavedBuildCompositionException(
                "The saved D&D ability generation roll count is invalid.");
        }

        return new AbilityGeneration(method!, rolls);
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, AbilityGeneration value,
        JsonSerializerOptions options)
    {
        throw new NotSupportedException("The persisted ability-generation converter is read-only.");
    }

    private static AbilityRoll ReadRoll(JsonElement value, JsonSerializerOptions options)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            throw new InvalidSavedBuildCompositionException("The saved D&D ability roll is null.");
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("A saved D&D ability roll must be an object.");
        }

        JsonElement diceValue = default;
        int? serializedTotal = null;
        var diceFound = false;
        var seenProperties = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject())
        {
            if (!seenProperties.Add(property.Name))
            {
                throw new JsonException($"The saved D&D ability roll repeats member '{property.Name}'.");
            }

            if (string.Equals(property.Name, nameof(AbilityRoll.Dice), StringComparison.Ordinal))
            {
                diceFound = true;
                diceValue = property.Value;
                continue;
            }

            if (string.Equals(property.Name, nameof(AbilityRoll.Total), StringComparison.Ordinal))
            {
                if (property.Value.ValueKind != JsonValueKind.Number
                    || !property.Value.TryGetInt32(out var total))
                {
                    throw new JsonException("The saved D&D ability Total must be an integer.");
                }

                serializedTotal = total;
                continue;
            }

            throw new JsonException($"The saved D&D ability roll member '{property.Name}' is unsupported.");
        }

        if (!diceFound)
        {
            throw new JsonException("A saved D&D ability roll is missing Dice.");
        }

        if (diceValue.ValueKind == JsonValueKind.Null)
        {
            throw new InvalidSavedBuildCompositionException("The saved D&D ability dice are null.");
        }

        if (diceValue.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("The saved D&D ability Dice must be an array.");
        }

        var dice = new List<int>();
        foreach (var die in diceValue.EnumerateArray())
        {
            dice.Add(die.Deserialize<int>(options));
        }

        if (dice.Count != 4 || dice.Any(die => die is < 1 or > 6))
        {
            throw new InvalidSavedBuildCompositionException(
                "The saved D&D ability roll must contain four six-sided dice.");
        }

        var roll = new AbilityRoll(dice);
        if (serializedTotal.HasValue && serializedTotal.Value != roll.Total)
        {
            throw new InvalidSavedBuildCompositionException(
                "The saved D&D ability roll Total does not match its dice.");
        }

        return roll;
    }
}

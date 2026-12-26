using System.Text.Json;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>Strict DND-owned feat declarations; parsing does not imply runtime effect support.</summary>
public sealed record FeatDefinitionProperty : IElementProperty
{
    private FeatDefinitionProperty(string category, Repeatability repeatability, Requirement prerequisite,
        AbilityDecision? abilityIncrease, bool benefitsComplete, IReadOnlyList<Effect> effects)
    {
        Category = category;
        Repeat = repeatability;
        Prerequisite = prerequisite;
        AbilityIncrease = abilityIncrease;
        BenefitsComplete = benefitsComplete;
        Effects = effects;
    }

    /// <summary>Gets the declared feat category.</summary>
    public string Category { get; }

    /// <summary>Gets the repeatability policy.</summary>
    public Repeatability Repeat { get; }

    /// <summary>Gets the independently evaluated prerequisite tree.</summary>
    public Requirement Prerequisite { get; }

    /// <summary>Gets the optional numeric Ability decision.</summary>
    public AbilityDecision? AbilityIncrease { get; }

    /// <summary>
    /// Gets the author's assertion that every benefit is represented in the declaration and Rules.
    /// </summary>
    public bool BenefitsComplete { get; }

    /// <summary>Gets typed non-reminder effect declarations.</summary>
    public IReadOnlyList<Effect> Effects { get; }

    /// <summary>Parses the bounded, strict successor feat declaration.</summary>
    public static FeatDefinitionProperty Parse(JsonElement raw)
    {
        Fields(raw, "kind", "category", "repeatability", "prerequisite", "abilityIncrease", "benefitsComplete", "effects");
        if (Text(raw, "kind") != "feat-definition")
        {
            throw Invalid();
        }

        var category = Text(raw, "category");
        if (category is not ("origin" or "general" or "fighting-style" or "epic-boon"))
        {
            throw Invalid();
        }

        var repeatability = ParseRepeatability(Required(raw, "repeatability"));
        var prerequisite = ParseRequirement(Required(raw, "prerequisite"), 0);
        var ability = raw.TryGetProperty("abilityIncrease", out var numeric) ? ParseAbility(numeric) : null;
        var complete = raw.TryGetProperty("benefitsComplete", out var attestation)
            && attestation.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => throw Invalid()
            };
        var effects = Array(raw, "effects").Select(ParseEffect).ToArray();
        if (effects.Select(effect => effect.Id).Distinct(StringComparer.Ordinal).Count() != effects.Length)
        {
            throw Invalid();
        }

        return new(category, repeatability, prerequisite, ability, complete, System.Array.AsReadOnly(effects));
    }

    internal void ValidateReferences(string elementType, IReadOnlyDictionary<string, ContentElement> elements)
    {
        var expectedType = Category switch
        {
            "origin" => "origin-feat",
            "general" => "general-feat",
            "fighting-style" => "fighting-style",
            "epic-boon" => "epic-boon",
            _ => throw Invalid()
        };
        if (elementType != expectedType)
        {
            throw Invalid();
        }

        if (AbilityIncrease is not null && AbilityIncrease.AbilityIds.Any(id =>
            !elements.TryGetValue(id, out var ability) || ability.Type != "ability" || ability.Property<AbilityProperty>() is null))
        {
            throw Invalid();
        }

        void Check(Requirement requirement)
        {
            if (requirement.Kind is "ability-score" or "feature")
            {
                var requiredType = requirement.Kind == "feature" ? "feature" : "ability";
                if (!elements.TryGetValue(requirement.ElementId!, out var reference) || reference.Type != requiredType
                    || (requiredType == "ability" && reference.Property<AbilityProperty>() is null))
                {
                    throw Invalid();
                }
            }

            foreach (var term in requirement.Terms)
            {
                Check(term);
            }
        }

        Check(Prerequisite);
    }

    /// <summary>Describes a repeatability policy and its optional distinct-choice key.</summary>
    public sealed record Repeatability(string Kind, string? DecisionId);

    /// <summary>Describes one prerequisite node; only fields relevant to its kind are non-null.</summary>
    public sealed record Requirement(string Kind, int? Minimum, string? ElementId, IReadOnlyList<Requirement> Terms);

    /// <summary>Describes the exact allowed Ability IDs, numeric shapes and source-specific cap.</summary>
    public sealed record AbilityDecision(string Id, int Maximum, IReadOnlyList<string> AbilityIds, IReadOnlyList<AbilityOption> Options);

    /// <summary>Describes a numeric option with a number of distinct Abilities and an amount for each.</summary>
    public sealed record AbilityOption(int Count, int Amount);

    /// <summary>Identifies one declared effect.</summary>
    public abstract record Effect(string Id);

    /// <summary>Describes a bonus restricted to ranged weapon attack rolls.</summary>
    public sealed record RangedWeaponAttackBonus(string Id, int Value) : Effect(Id);

    /// <summary>Describes a named sense and its range in feet.</summary>
    public sealed record Sense(string Id, string Name, int RangeFeet) : Effect(Id);

    /// <summary>Describes a selection of skill and/or tool proficiencies.</summary>
    public sealed record ProficiencyChoice(string Id, int Count, IReadOnlyList<string> Types) : Effect(Id);

    /// <summary>Describes adding an Ability modifier to eligible Light-weapon extra damage only if absent.</summary>
    public sealed record LightWeaponExtraDamageAbilityModifier(string Id) : Effect(Id);

    /// <summary>Describes a qualifying two-handed melee die's minimum instruction.</summary>
    public sealed record MeleeTwoHandDamageDieMinimum(string Id, int RolledAtMost, int TreatedAs) : Effect(Id);

    private static Repeatability ParseRepeatability(JsonElement raw)
    {
        Fields(raw, "kind", "decisionId");
        var kind = Text(raw, "kind");
        var hasDecision = raw.TryGetProperty("decisionId", out _);
        if (kind == "different-choice")
        {
            return new(kind, Text(raw, "decisionId"));
        }

        if (kind is not ("once" or "repeatable") || hasDecision)
        {
            throw Invalid();
        }

        return new(kind, null);
    }

    private static Requirement ParseRequirement(JsonElement raw, int depth)
    {
        if (depth > 8)
        {
            throw Invalid();
        }

        Fields(raw, "kind", "minimum", "elementId", "terms");
        var kind = Text(raw, "kind");
        var hasMinimum = raw.TryGetProperty("minimum", out _);
        var hasElement = raw.TryGetProperty("elementId", out _);
        var hasTerms = raw.TryGetProperty("terms", out _);
        if (kind is "all" or "any")
        {
            if (hasMinimum || hasElement || !hasTerms)
            {
                throw Invalid();
            }

            var terms = Array(raw, "terms").Select(term => ParseRequirement(term, depth + 1)).ToArray();
            return terms.Length == 0 ? throw Invalid() : new(kind, null, null, System.Array.AsReadOnly(terms));
        }

        if (kind == "none" && !hasMinimum && !hasElement && !hasTerms)
        {
            return new(kind, null, null, []);
        }

        if (kind == "feature" && !hasMinimum && hasElement && !hasTerms)
        {
            return new(kind, null, Text(raw, "elementId"), []);
        }

        if (kind == "character-level" && hasMinimum && !hasElement && !hasTerms)
        {
            var minimum = Integer(raw, "minimum");
            return minimum is >= 1 and <= 20 ? new(kind, minimum, null, []) : throw Invalid();
        }

        if (kind == "ability-score" && hasMinimum && hasElement && !hasTerms)
        {
            var minimum = Integer(raw, "minimum");
            return minimum is >= 1 and <= 30 ? new(kind, minimum, Text(raw, "elementId"), []) : throw Invalid();
        }

        throw Invalid();
    }

    private static AbilityDecision ParseAbility(JsonElement raw)
    {
        Fields(raw, "id", "maximum", "abilityIds", "options");
        var id = Text(raw, "id");
        var maximum = Integer(raw, "maximum");
        var abilities = Array(raw, "abilityIds").Select(StringValue).ToArray();
        var options = Array(raw, "options").Select(option =>
        {
            Fields(option, "count", "amount");
            return new AbilityOption(Integer(option, "count"), Integer(option, "amount"));
        }).ToArray();
        if (maximum is not (20 or 30) || abilities.Length == 0
            || abilities.Distinct(StringComparer.Ordinal).Count() != abilities.Length
            || options.Length == 0 || options.Distinct().Count() != options.Length
            || options.Any(option => option.Count is < 1 or > 2 || option.Amount is < 1 or > 2
                || option.Count > abilities.Length || option.Count == 2 && option.Amount != 1
                || maximum == 30 && (option.Count != 1 || option.Amount != 1)))
        {
            throw Invalid();
        }

        return new(id, maximum, System.Array.AsReadOnly(abilities), System.Array.AsReadOnly(options));
    }

    private static Effect ParseEffect(JsonElement raw)
    {
        var kind = Text(raw, "kind");
        if (kind == "ranged-weapon-attack-bonus")
        {
            Fields(raw, "kind", "id", "value");
            var value = Integer(raw, "value");
            return value is >= 1 and <= 30 ? new RangedWeaponAttackBonus(Text(raw, "id"), value) : throw Invalid();
        }

        if (kind == "sense")
        {
            Fields(raw, "kind", "id", "sense", "rangeFeet");
            var range = Integer(raw, "rangeFeet");
            var sense = Text(raw, "sense");
            return sense == "truesight" && range is >= 1 and <= 1000
                ? new Sense(Text(raw, "id"), sense, range) : throw Invalid();
        }

        if (kind == "light-weapon-extra-damage-ability-modifier")
        {
            Fields(raw, "kind", "id");
            return new LightWeaponExtraDamageAbilityModifier(Text(raw, "id"));
        }

        if (kind == "melee-two-hand-damage-die-minimum")
        {
            Fields(raw, "kind", "id", "rolledAtMost", "treatedAs");
            var rolledAtMost = Integer(raw, "rolledAtMost");
            var treatedAs = Integer(raw, "treatedAs");
            return rolledAtMost == 2 && treatedAs == 3
                ? new MeleeTwoHandDamageDieMinimum(Text(raw, "id"), rolledAtMost, treatedAs)
                : throw Invalid();
        }

        if (kind == "proficiency-choice")
        {
            Fields(raw, "kind", "id", "count", "types");
            var count = Integer(raw, "count");
            var types = Array(raw, "types").Select(StringValue).ToArray();
            if (count is < 1 or > 20 || types.Length == 0
                || types.Any(type => type is not ("skill" or "tool"))
                || types.Distinct(StringComparer.Ordinal).Count() != types.Length)
            {
                throw Invalid();
            }

            return new ProficiencyChoice(Text(raw, "id"), count, System.Array.AsReadOnly(types));
        }

        throw Invalid();
    }

    private static void Fields(JsonElement raw, params string[] allowed)
    {
        if (raw.ValueKind != JsonValueKind.Object)
        {
            throw Invalid();
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        if (raw.EnumerateObject().Any(property =>
            !allowed.Contains(property.Name, StringComparer.Ordinal) || !names.Add(property.Name)))
        {
            throw Invalid();
        }
    }

    private static JsonElement Required(JsonElement raw, string name)
    {
        return raw.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : throw Invalid();
    }

    private static IEnumerable<JsonElement> Array(JsonElement raw, string name)
    {
        var value = Required(raw, name);
        return value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().ToArray() : throw Invalid();
    }

    private static string Text(JsonElement raw, string name)
    {
        return StringValue(Required(raw, name));
    }

    private static string StringValue(JsonElement raw)
    {
        return raw.ValueKind == JsonValueKind.String && raw.GetString() is { } value && !string.IsNullOrWhiteSpace(value)
                ? value : throw Invalid();
    }

    private static int Integer(JsonElement raw, string name)
    {
        var value = Required(raw, name);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : throw Invalid();
    }

    private static InvalidOperationException Invalid()
    {
        return new("The D&D feat declaration is unsupported or invalid.");
    }
}

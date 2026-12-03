using System.Text.Json;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// Typed, non-executable Fighter and Champion progression declarations for the approved F05 pack.
/// </summary>
public sealed record FighterAdvancementProperty : IElementProperty
{
    private static readonly int[] _abilityScoreImprovementLevels = [4, 6, 8, 12, 14, 16];
    private static readonly int[] _championLevels = [3, 7, 10, 15, 18];

    internal FighterAdvancementProperty(
        int hitPointDie,
        AbilityScoreImprovementDeclaration abilityScoreImprovement,
        IReadOnlyList<FighterClassLevelDeclaration> classLevels,
        IReadOnlyList<SubclassAdvancementDeclaration> subclasses)
    {
        HitPointDie = hitPointDie;
        AbilityScoreImprovement = abilityScoreImprovement with
        {
            IncreaseChoices = Snapshot(abilityScoreImprovement.IncreaseChoices)
        };
        ClassLevels = Snapshot(classLevels.Select(level => level with
        {
            Grants = Snapshot(level.Grants)
        }));
        Subclasses = Snapshot(subclasses.Select(subclass => subclass with
        {
            Levels = Snapshot(subclass.Levels.Select(level => level with
            {
                Grants = Snapshot(level.Grants)
            }))
        }));
    }

    /// <summary>Gets the Fighter Hit Point die size declared by the pinned content.</summary>
    public int HitPointDie { get; }

    /// <summary>Gets the declared repeatable Ability Score Improvement.</summary>
    public AbilityScoreImprovementDeclaration AbilityScoreImprovement { get; }

    /// <summary>Gets the ordered Fighter class-level declarations.</summary>
    public IReadOnlyList<FighterClassLevelDeclaration> ClassLevels { get; }

    /// <summary>Gets the declared subclass progressions.</summary>
    public IReadOnlyList<SubclassAdvancementDeclaration> Subclasses { get; }

    /// <summary>Parses and validates the exact supported Fighter advancement declaration.</summary>
    public static FighterAdvancementProperty Parse(JsonElement raw)
    {
        Fields(raw, "kind", "hitPointDie", "abilityScoreImprovement", "classLevels", "subclasses");
        if (Text(raw, "kind") != "fighter-advancement")
        {
            throw Invalid();
        }

        var hitPointDie = Integer(raw, "hitPointDie");
        var abilityScoreImprovement = ParseAbilityScoreImprovement(Required(raw, "abilityScoreImprovement"));
        var classLevels = ReadArray(raw, "classLevels")
            .Select(ParseClassLevel)
            .ToArray();
        var subclasses = ReadArray(raw, "subclasses")
            .Select(ParseSubclass)
            .ToArray();

        ValidateProgression(hitPointDie, abilityScoreImprovement, classLevels, subclasses);
        return new(hitPointDie, abilityScoreImprovement, classLevels, subclasses);
    }

    /// <summary>
    /// Determines whether every value in this immutable declaration matches another declaration.
    /// </summary>
    /// <param name="other">The declaration to compare against.</param>
    /// <returns><see langword="true"/> when all scalar values and nested sequences match.</returns>
    public bool HasSameDeclarationAs(FighterAdvancementProperty other)
    {
        ArgumentNullException.ThrowIfNull(other);

        return HitPointDie == other.HitPointDie
            && AbilityScoreImprovement.Category == other.AbilityScoreImprovement.Category
            && AbilityScoreImprovement.Repeatable == other.AbilityScoreImprovement.Repeatable
            && AbilityScoreImprovement.MaximumAbilityScore == other.AbilityScoreImprovement.MaximumAbilityScore
            && AbilityScoreImprovement.IncreaseChoices.SequenceEqual(other.AbilityScoreImprovement.IncreaseChoices)
            && ClassLevels.Count == other.ClassLevels.Count
            && ClassLevels.Zip(other.ClassLevels, ClassLevelDeclarationsMatch).All(matches => matches)
            && Subclasses.Count == other.Subclasses.Count
            && Subclasses.Zip(other.Subclasses, SubclassDeclarationsMatch).All(matches => matches);
    }

    /// <summary>Describes the repeatable Ability Score Improvement declared for Fighter.</summary>
    public sealed record AbilityScoreImprovementDeclaration(
        string Category,
        bool Repeatable,
        int MaximumAbilityScore,
        IReadOnlyList<AbilityIncreaseChoice> IncreaseChoices);

    /// <summary>Describes one permitted ability-increase alternative.</summary>
    public sealed record AbilityIncreaseChoice(int AbilityCount, int IncreaseEachBy, bool AbilitiesMustDiffer);

    /// <summary>Describes one declared Fighter class level.</summary>
    public sealed record FighterClassLevelDeclaration(
        int Level,
        IReadOnlyList<string> Grants,
        string? SubclassChoice,
        AdvancementChoiceDeclaration? AdvancementChoice,
        FixedHitPointGainDeclaration? FixedHitPointGain,
        int WeaponMasteryChoices,
        int SecondWindUses,
        int? ActionSurgeUses,
        int? ExtraAttackCount,
        int? IndomitableUses);

    /// <summary>Describes a fixed post-first-level Hit Point gain.</summary>
    public sealed record FixedHitPointGainDeclaration(int Base, string AbilityModifier);

    /// <summary>
    /// Describes a typed ASI-or-feat or feat opportunity, with feat prerequisite level context kept
    /// distinct from the Fighter class-level opportunity.
    /// </summary>
    /// <param name="IncludesEpicBoon">
    /// An explicitly declared inclusion value, or <see langword="null"/> when omitted. Omission does
    /// not exclude a category permitted by <paramref name="FeatCategoryScope"/>.
    /// </param>
    /// <param name="LevelPrerequisiteContext">
    /// The default context for feat level prerequisites; the opportunity itself remains a Fighter class level.
    /// </param>
    public sealed record AdvancementChoiceDeclaration(
        string Kind,
        string FeatCategoryScope,
        string FeatPrerequisitePolicy,
        string FeatRepeatabilityPolicy,
        bool IncludesAbilityScoreImprovement,
        bool? IncludesEpicBoon,
        FeatLevelPrerequisiteContext LevelPrerequisiteContext);

    /// <summary>
    /// Describes the default level context for feat prerequisites; class-specific feat text can override it.
    /// </summary>
    public enum FeatLevelPrerequisiteContext
    {
        /// <summary>Use Character Level unless the feat explicitly specifies a class-level requirement.</summary>
        CharacterLevelUnlessFeatSpecifiesClassLevel
    }

    /// <summary>Describes one supported subclass's level thresholds.</summary>
    public sealed record SubclassAdvancementDeclaration(
        string Id,
        int Level,
        IReadOnlyList<SubclassLevelDeclaration> Levels);

    /// <summary>Describes one subclass threshold and its optional player choice.</summary>
    public sealed record SubclassLevelDeclaration(
        int Level,
        IReadOnlyList<string> Grants,
        SubclassChoiceDeclaration? Choice);

    /// <summary>Describes a typed choice offered at a subclass threshold.</summary>
    public sealed record SubclassChoiceDeclaration(string Type, int Count);

    private static AbilityScoreImprovementDeclaration ParseAbilityScoreImprovement(JsonElement raw)
    {
        Fields(raw, "category", "repeatable", "maximumAbilityScore", "increaseChoices");
        var choices = ReadArray(raw, "increaseChoices")
            .Select(value =>
            {
                Fields(value, "abilityCount", "increaseEachBy", "abilitiesMustDiffer");
                return new AbilityIncreaseChoice(
                    Integer(value, "abilityCount"),
                    Integer(value, "increaseEachBy"),
                    Boolean(value, "abilitiesMustDiffer", required: false));
            })
            .ToArray();

        return new AbilityScoreImprovementDeclaration(
            Text(raw, "category"),
            Boolean(raw, "repeatable"),
            Integer(raw, "maximumAbilityScore"),
            Array.AsReadOnly(choices));
    }

    private static FighterClassLevelDeclaration ParseClassLevel(JsonElement raw)
    {
        Fields(raw,
            "level", "grants", "subclassChoice", "advancementChoice", "fixedHitPointGain",
            "weaponMasteryChoices", "secondWindUses", "actionSurgeUses", "extraAttackCount",
            "indomitableUses");
        var grants = raw.TryGetProperty("grants", out var declaredGrants)
            ? StringArray(declaredGrants)
            : [];
        var fixedHitPointGain = raw.TryGetProperty("fixedHitPointGain", out var declaredGain)
            ? ParseFixedHitPointGain(declaredGain)
            : null;
        var advancementChoice = raw.TryGetProperty("advancementChoice", out var declaredChoice)
            ? ParseAdvancementChoice(declaredChoice)
            : null;

        return new FighterClassLevelDeclaration(
            Integer(raw, "level"),
            Array.AsReadOnly(grants),
            OptionalText(raw, "subclassChoice"),
            advancementChoice,
            fixedHitPointGain,
            Integer(raw, "weaponMasteryChoices"),
            Integer(raw, "secondWindUses"),
            OptionalInteger(raw, "actionSurgeUses"),
            OptionalInteger(raw, "extraAttackCount"),
            OptionalInteger(raw, "indomitableUses"));
    }

    private static FixedHitPointGainDeclaration ParseFixedHitPointGain(JsonElement raw)
    {
        Fields(raw, "base", "abilityModifier");
        return new FixedHitPointGainDeclaration(Integer(raw, "base"), Text(raw, "abilityModifier"));
    }

    private static AdvancementChoiceDeclaration ParseAdvancementChoice(JsonElement raw)
    {
        Fields(raw,
            "kind", "featCategoryScope", "featPrerequisitePolicy", "featRepeatabilityPolicy",
            "includesAbilityScoreImprovement", "includesEpicBoon");
        var featCategoryScope = Text(raw, "featCategoryScope");
        var includesEpicBoon = OptionalBoolean(raw, "includesEpicBoon");
        if (featCategoryScope == "any" && includesEpicBoon == false)
        {
            throw Invalid();
        }

        return new AdvancementChoiceDeclaration(
            Text(raw, "kind"),
            featCategoryScope,
            Text(raw, "featPrerequisitePolicy"),
            Text(raw, "featRepeatabilityPolicy"),
            Boolean(raw, "includesAbilityScoreImprovement"),
            includesEpicBoon,
            FeatLevelPrerequisiteContext.CharacterLevelUnlessFeatSpecifiesClassLevel);
    }

    private static SubclassAdvancementDeclaration ParseSubclass(JsonElement raw)
    {
        Fields(raw, "id", "level", "levels");
        var levels = ReadArray(raw, "levels").Select(ParseSubclassLevel).ToArray();
        return new SubclassAdvancementDeclaration(Text(raw, "id"), Integer(raw, "level"),
            Array.AsReadOnly(levels));
    }

    private static SubclassLevelDeclaration ParseSubclassLevel(JsonElement raw)
    {
        Fields(raw, "level", "grants", "choice");
        var choice = raw.TryGetProperty("choice", out var declaredChoice)
            ? ParseSubclassChoice(declaredChoice)
            : null;
        return new SubclassLevelDeclaration(
            Integer(raw, "level"),
            Array.AsReadOnly(StringArray(Required(raw, "grants"))),
            choice);
    }

    private static SubclassChoiceDeclaration ParseSubclassChoice(JsonElement raw)
    {
        Fields(raw, "type", "count");
        return new SubclassChoiceDeclaration(Text(raw, "type"), Integer(raw, "count"));
    }

    private static void ValidateProgression(
        int hitPointDie,
        AbilityScoreImprovementDeclaration abilityScoreImprovement,
        IReadOnlyList<FighterClassLevelDeclaration> classLevels,
        IReadOnlyList<SubclassAdvancementDeclaration> subclasses)
    {
        if (hitPointDie != 10
            || abilityScoreImprovement.Category != "general"
            || !abilityScoreImprovement.Repeatable
            || abilityScoreImprovement.MaximumAbilityScore != 20
            || abilityScoreImprovement.IncreaseChoices.Count != 2
            || abilityScoreImprovement.IncreaseChoices[0] != new AbilityIncreaseChoice(1, 2, false)
            || abilityScoreImprovement.IncreaseChoices[1] != new AbilityIncreaseChoice(2, 1, true)
            || classLevels.Count != 20
            || subclasses.Count != 1)
        {
            throw Invalid();
        }

        for (var index = 0; index < classLevels.Count; index++)
        {
            var level = classLevels[index];
            var expectedLevel = index + 1;
            var expectedMasteries = expectedLevel switch
            {
                <= 3 => 3,
                <= 9 => 4,
                <= 15 => 5,
                _ => 6
            };
            var expectedSecondWindUses = expectedLevel switch
            {
                <= 3 => 2,
                <= 9 => 3,
                _ => 4
            };
            var expectedGrants = ExpectedFighterGrants(expectedLevel);
            var expectedChoice = ExpectedAdvancementChoice(expectedLevel);
            if (level.Level != expectedLevel
                || level.WeaponMasteryChoices != expectedMasteries
                || level.SecondWindUses != expectedSecondWindUses
                || !level.Grants.SequenceEqual(expectedGrants, StringComparer.Ordinal)
                || level.SubclassChoice != (expectedLevel == 3 ? "srd521:subclass:champion" : null)
                || level.AdvancementChoice != expectedChoice
                || level.FixedHitPointGain != (expectedLevel == 1
                    ? null
                    : new FixedHitPointGainDeclaration(6, "constitution"))
                || level.ActionSurgeUses != (expectedLevel switch { 2 => 1, 17 => 2, _ => null })
                || level.ExtraAttackCount != (expectedLevel switch { 5 => 2, 11 => 3, 20 => 4, _ => null })
                || level.IndomitableUses != (expectedLevel switch { 9 => 1, 13 => 2, 17 => 3, _ => null }))
            {
                throw Invalid();
            }
        }

        var champion = subclasses[0];
        if (champion.Id != "srd521:subclass:champion"
            || champion.Level != 3
            || champion.Levels.Count != _championLevels.Length)
        {
            throw Invalid();
        }

        for (var index = 0; index < _championLevels.Length; index++)
        {
            var level = champion.Levels[index];
            var expectedLevel = _championLevels[index];
            var expectedGrants = expectedLevel switch
            {
                3 => new[] { "srd521:feature:improved-critical", "srd521:feature:remarkable-athlete" },
                7 => new[] { "srd521:feature:additional-fighting-style" },
                10 => new[] { "srd521:feature:heroic-warrior" },
                15 => new[] { "srd521:feature:superior-critical" },
                _ => new[] { "srd521:feature:survivor" }
            };
            var expectedChoice = expectedLevel == 7 ? new SubclassChoiceDeclaration("fighting-style", 1) : null;
            if (level.Level != expectedLevel
                || !level.Grants.SequenceEqual(expectedGrants, StringComparer.Ordinal)
                || level.Choice != expectedChoice)
            {
                throw Invalid();
            }
        }
    }

    private static string[] ExpectedFighterGrants(int level)
    {
        return level switch
        {
            2 => ["srd521:feature:action-surge", "srd521:feature:tactical-mind"],
            5 => ["srd521:feature:extra-attack", "srd521:feature:tactical-shift"],
            9 => ["srd521:feature:tactical-master", "srd521:feature:indomitable"],
            13 => ["srd521:feature:studied-attacks", "srd521:feature:indomitable"],
            _ => []
        };
    }

    private static AdvancementChoiceDeclaration? ExpectedAdvancementChoice(int level)
    {
        if (_abilityScoreImprovementLevels.Contains(level))
        {
            return new("asi-or-feat", "any", "must-be-met-unless-explicitly-waived",
                "once-unless-feat-declares-repeatable", true, null,
                FeatLevelPrerequisiteContext.CharacterLevelUnlessFeatSpecifiesClassLevel);
        }

        return level == 19
            ? new("feat", "any", "must-be-met-unless-explicitly-waived",
                "once-unless-feat-declares-repeatable", true, true,
                FeatLevelPrerequisiteContext.CharacterLevelUnlessFeatSpecifiesClassLevel)
            : null;
    }

    private static bool ClassLevelDeclarationsMatch(
        FighterClassLevelDeclaration left,
        FighterClassLevelDeclaration right)
    {
        return left.Level == right.Level
        && left.Grants.SequenceEqual(right.Grants, StringComparer.Ordinal)
        && left.SubclassChoice == right.SubclassChoice
        && left.AdvancementChoice == right.AdvancementChoice
        && left.FixedHitPointGain == right.FixedHitPointGain
        && left.WeaponMasteryChoices == right.WeaponMasteryChoices
        && left.SecondWindUses == right.SecondWindUses
        && left.ActionSurgeUses == right.ActionSurgeUses
        && left.ExtraAttackCount == right.ExtraAttackCount
        && left.IndomitableUses == right.IndomitableUses;
    }

    private static bool SubclassDeclarationsMatch(
        SubclassAdvancementDeclaration left,
        SubclassAdvancementDeclaration right)
    {
        return left.Id == right.Id
        && left.Level == right.Level
        && left.Levels.Count == right.Levels.Count
        && left.Levels.Zip(right.Levels, SubclassLevelDeclarationsMatch).All(matches => matches);
    }

    private static bool SubclassLevelDeclarationsMatch(SubclassLevelDeclaration left, SubclassLevelDeclaration right)
    {
        return left.Level == right.Level
        && left.Grants.SequenceEqual(right.Grants, StringComparer.Ordinal)
        && left.Choice == right.Choice;
    }

    private static IReadOnlyList<T> Snapshot<T>(IEnumerable<T> values)
    {
        return Array.AsReadOnly(values.ToArray());
    }

    private static JsonElement[] ReadArray(JsonElement raw, string field)
    {
        var value = Required(raw, field);
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw Invalid();
        }

        return value.EnumerateArray().ToArray();
    }

    private static string[] StringArray(JsonElement raw)
    {
        if (raw.ValueKind != JsonValueKind.Array)
        {
            throw Invalid();
        }

        var values = raw.EnumerateArray().Select(value =>
        {
            if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            {
                throw Invalid();
            }

            return value.GetString()!;
        }).ToArray();
        if (values.Distinct(StringComparer.Ordinal).Count() != values.Length)
        {
            throw Invalid();
        }

        return values;
    }

    private static JsonElement Required(JsonElement raw, string field)
    {
        return raw.TryGetProperty(field, out var value) ? value : throw Invalid();
    }

    private static int Integer(JsonElement raw, string field)
    {
        var value = Required(raw, field);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var result)
            ? result
            : throw Invalid();
    }

    private static int? OptionalInteger(JsonElement raw, string field)
    {
        return raw.TryGetProperty(field, out _) ? Integer(raw, field) : null;
    }

    private static bool Boolean(JsonElement raw, string field, bool required = true)
    {
        if (!raw.TryGetProperty(field, out var value))
        {
            if (!required)
            {
                return false;
            }

            throw Invalid();
        }

        return value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : throw Invalid();
    }

    private static bool? OptionalBoolean(JsonElement raw, string field)
    {
        return raw.TryGetProperty(field, out _) ? Boolean(raw, field) : null;
    }

    private static string Text(JsonElement raw, string field)
    {
        var value = Required(raw, field);
        return value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!
            : throw Invalid();
    }

    private static string? OptionalText(JsonElement raw, string field)
    {
        if (!raw.TryGetProperty(field, out var value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()
            : throw Invalid();
    }

    private static void Fields(JsonElement raw, params string[] names)
    {
        if (raw.ValueKind != JsonValueKind.Object
            || raw.EnumerateObject().Any(property => !names.Contains(property.Name, StringComparer.Ordinal)))
        {
            throw Invalid();
        }
    }

    private static InvalidOperationException Invalid()
    {
        return new("The D&D mechanics content contains an unsupported or invalid declaration.");
    }
}

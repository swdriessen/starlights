using System.Globalization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Validates persisted Fighter references against the exact immutable F05 declaration.</summary>
internal sealed class FighterAdvancementReferenceValidator
{
    private const string _fighterElementId = "srd521:class:fighter";
    private const string _f05PackId = "srd-5.2.1-f05";
    private const string _expectedF05RawPackSha256 =
        "0739FCA0A30F7D2051252E102D0EEFE786D4A1E15920F5AA56E647CACC7F380D";

    private readonly CharacterCapabilityKey _key;
    private readonly ContentPack _pack;
    private readonly FighterAdvancementProperty _advancement;

    internal FighterAdvancementReferenceValidator(
        CharacterCapabilityKey key,
        string expectedRawPackSha256,
        ContentPack pack,
        FighterAdvancementProperty advancement)
    {
        if (key.RulesetId != "DND5E5"
            || key.PackId != _f05PackId
            || key.PackVersion is not ("1.0.0" or "1.1.0" or "1.2.0" or "1.3.0")
            || key.CharacterElementId != "srd521:character:default"
            || key.CapabilityId != "character-advancement"
            || key.ContractVersion != 1
            || (key.PackVersion == "1.0.0" && expectedRawPackSha256 != _expectedF05RawPackSha256)
            || !IsSha256(expectedRawPackSha256)
            || pack.PackId != _f05PackId
            || pack.Version != key.PackVersion
            || !StringComparer.Ordinal.Equals(pack.RawPackSha256, expectedRawPackSha256)
            || !pack.Elements.TryGetValue(_fighterElementId, out var fighter)
            || fighter.Type != "class"
            || fighter.Property<FighterAdvancementProperty>() is not { } parsed
            || !parsed.HasSameDeclarationAs(advancement))
        {
            throw new CompositionContentValidatorConfigurationException(
                "The persisted Fighter validator is not bound to the exact digest-verified F05 declaration.");
        }

        _key = key;
        _pack = pack;
        _advancement = parsed;
    }

    internal void Validate(FighterAdvancementFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        facts.ValidateStructure();
        var expectedFactVersion = _key.PackVersion == "1.0.0" ? 1 : 2;
        if (!facts.MatchesPinnedFactVersion(expectedFactVersion)
            || (_key.PackVersion == "1.0.0" && facts.AbilityIncreases is { Count: > 0 }))
        {
            throw Invalid();
        }

        ValidateReferences(facts);
    }

    internal void ValidateMigratedReferences(FighterAdvancementFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        facts.ValidateStructure();
        if (facts.Version != 5 || _key.PackVersion != "1.3.0"
            || _pack.RawPackSha256 != FighterMigrationBaseline.TargetPackDigest)
        {
            throw Invalid();
        }

        ValidateReferences(facts);
    }

    private void ValidateReferences(FighterAdvancementFacts facts)
    {
        ValidateClassIntent(_pack, _key.CharacterElementId, _advancement, facts.Entries, facts.ClassChoices);
        if (_key.PackVersion != "1.0.0")
        {
            ValidateSuccessorNumericReferences(_pack, _advancement, facts);
        }
    }

    // The complete path validates HP structure before invoking this common reference
    // primitive. Calculation-only callers must independently establish root/entry proof.
    internal static void ValidateClassIntent(ContentPack pack, string characterElementId,
        FighterAdvancementProperty advancement, IReadOnlyList<FighterAdvancementFacts.ClassEntry> classEntries,
        IReadOnlyList<FighterAdvancementFacts.ClassChoice> classChoices)
    {
        var classOccurrence = $"{characterElementId}/class";
        var entries = new Dictionary<string, FighterAdvancementFacts.ClassEntry>(StringComparer.Ordinal);
        foreach (var entry in classEntries)
        {
            if (entry.ClassElementId != _fighterElementId
                || entry.GrantOccurrence != classOccurrence
                || entry.Order != 0
                || !pack.Elements.TryGetValue(entry.ClassElementId, out var classElement)
                || classElement.Type != "class"
                || classElement.Property<FighterAdvancementProperty>() is not { } entryAdvancement
                || !entryAdvancement.HasSameDeclarationAs(advancement)
                || !entries.TryAdd(entry.EntryId, entry))
            {
                throw Invalid();
            }
        }

        foreach (var choice in classChoices)
        {
            if (!entries.TryGetValue(choice.EntryId, out var entry)
                || (RootMasteryRule(pack, choice) is not null
                    && !choice.GrantPath.SequenceEqual([entry.GrantOccurrence, entry.ClassElementId], StringComparer.Ordinal))
                || !IsChoiceReferenceSupported(pack, advancement, choice))
            {
                throw Invalid();
            }
        }

    }

    internal static bool IsSha256(string? value)
    {
        return value is { Length: 64 } && value.All(character =>
                character is >= '0' and <= '9' or >= 'A' and <= 'F');
    }

    internal static bool IsChoiceReferenceSupported(
        ContentPack pack,
        FighterAdvancementProperty advancement,
        FighterAdvancementFacts.ClassChoice choice)
    {
        if (RootMasteryRule(pack, choice) is { } mastery)
        {
            return choice.Answers.All(answer => pack.Elements.TryGetValue(answer, out var element)
                && ContentPack.Matches(mastery, element)
                && element.Property<WeaponMasteryProperty>() is { } property
                && pack.Elements.TryGetValue(property.WeaponId, out var weapon)
                && (weapon.Property<WeaponProfileProperty>() is not null || weapon.Property<WeaponProperty>() is not null));
        }

        if (choice.GrantPath.Count == 2
            && StringComparer.Ordinal.Equals(choice.GrantPath[0], _fighterElementId)
            && TryReadCanonicalLevel(choice.GrantPath[1], "class-level:", out var classLevel))
        {
            var declaration = advancement.ClassLevels.SingleOrDefault(level => level.Level == classLevel);
            if (declaration is null)
            {
                return false;
            }

            if (choice.DecisionId == "subclass")
            {
                return declaration.SubclassChoice is { } subclassId
                    && HasElement(pack, subclassId, "subclass")
                    && choice.Answers.All(answer =>
                        StringComparer.Ordinal.Equals(answer, subclassId));
            }

            if (choice.DecisionId == "advancement"
                && declaration.AdvancementChoice is
                {
                    Kind: "asi-or-feat" or "feat",
                    FeatCategoryScope: "any"
                })
            {
                return choice.Answers.All(answer =>
                    pack.Elements.TryGetValue(answer, out var element)
                    && (element.Type is "origin-feat" or "fighting-style"
                        || (pack.Version is "1.1.0" or "1.2.0" or "1.3.0"
                            && element.Type is "general-feat" or "epic-boon")));
            }

            return false;
        }

        if (choice.GrantPath.Count != 3
            || !StringComparer.Ordinal.Equals(choice.GrantPath[0], _fighterElementId)
            || !TryReadCanonicalLevel(choice.GrantPath[2], "subclass-level:", out var subclassLevel))
        {
            return false;
        }

        var subclass = advancement.Subclasses.SingleOrDefault(candidate =>
            StringComparer.Ordinal.Equals(candidate.Id, choice.GrantPath[1]));
        var subclassChoice = subclass is null
            ? null
            : advancement.ClassLevels.SingleOrDefault(classLevel =>
                StringComparer.Ordinal.Equals(classLevel.SubclassChoice, subclass.Id));
        if (subclass is null
            || !HasElement(pack, subclass.Id, "subclass")
            || subclassChoice is null
            || subclassChoice.Level != subclass.Level)
        {
            return false;
        }

        var level = subclass.Levels.SingleOrDefault(candidate => candidate.Level == subclassLevel);
        if (level is null
            || level.Grants.Any(grant => !HasElement(pack, grant, "feature"))
            || level.Choice is not { Count: > 0 } declaredChoice
            || !StringComparer.Ordinal.Equals(choice.DecisionId, declaredChoice.Type))
        {
            return false;
        }

        return choice.Answers.All(answer => HasElement(pack, answer, declaredChoice.Type));
    }

    // The pinned root host, not a suffix or a display label, declares this decision.
    internal static ContentRule? RootMasteryRule(ContentPack pack, FighterAdvancementFacts.ClassChoice choice)
    {
        if (pack.PackId != _f05PackId || pack.Version is not ("1.1.0" or "1.2.0" or "1.3.0")
            || choice.DecisionId != "masteries"
            || !choice.GrantPath.SequenceEqual(["srd521:character:default/class", _fighterElementId], StringComparer.Ordinal)
            || !pack.Elements.TryGetValue(_fighterElementId, out var fighter))
        {
            return null;
        }

        var rules = fighter.Rules.Where(rule => rule.Id == "masteries" && rule.Kind == "selection").Take(2).ToArray();
        return rules.Length == 1 ? rules[0] : null;
    }

    // Reference validity is independent of whether the retained parent answer is currently active.
    // In particular, replacing an answer must not erase the old feat's numeric child.
    internal static void ValidateSuccessorNumericReferences(
        ContentPack pack,
        FighterAdvancementProperty advancement,
        FighterAdvancementFacts facts)
    {
        facts.ValidateStructure();
        if (pack.PackId != _f05PackId || pack.Version is not ("1.1.0" or "1.2.0" or "1.3.0")
            || (facts.Version is not (2 or 3 or 4)
                && !(facts.Version == 5 && pack.Version == "1.3.0"
                    && pack.RawPackSha256 == FighterMigrationBaseline.TargetPackDigest)))
        {
            throw Invalid();
        }

        foreach (var decision in facts.AbilityIncreases!)
        {
            var parent = new FighterAdvancementFacts.ClassChoice(
                decision.EntryId, decision.GrantPath, decision.DecisionId, [decision.FeatElementId]);
            if (!facts.Entries.Any(entry => entry.EntryId == decision.EntryId && entry.ClassElementId == _fighterElementId)
                || !IsChoiceReferenceSupported(pack, advancement, parent)
                || !pack.Elements.TryGetValue(decision.FeatElementId, out var feat)
                || feat.Property<FeatDefinitionProperty>()?.AbilityIncrease is not { } numeric
                || !StringComparer.Ordinal.Equals(numeric.Id, decision.ChildDecisionId)
                || decision.Increases.Any(increase => !numeric.AbilityIds.Contains(increase.AbilityElementId, StringComparer.Ordinal))
                || !numeric.Options.Any(option => option.Count == decision.Increases.Count
                    && decision.Increases.All(increase => increase.Amount == option.Amount)))
            {
                throw Invalid();
            }
        }
    }

    private static bool HasElement(ContentPack pack, string id, string type)
    {
        return pack.Elements.TryGetValue(id, out var element)
                && StringComparer.Ordinal.Equals(element.Type, type);
    }

    private static bool TryReadCanonicalLevel(string value, string prefix, out int level)
    {
        level = 0;
        if (!value.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var digits = value.AsSpan(prefix.Length);
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out level)
            && level is >= 1 and <= 20
            && StringComparer.Ordinal.Equals(
                digits.ToString(),
                level.ToString(CultureInfo.InvariantCulture));
    }

    private static InvalidSavedBuildCompositionException Invalid()
    {
        return new("The saved D&D Fighter advancement references invalid pinned content.");
    }
}

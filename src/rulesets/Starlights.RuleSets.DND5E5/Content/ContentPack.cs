using System.Globalization;
using System.Text.Json;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Content.Components;
using Starlights.RuleSets.DND5E5.Content.Spells;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// Parses and validates the reference build's explicit, non-executable content subset.
/// </summary>
public sealed class ContentPack
{
    private const string _referencePackId = "srd-5.2.1";
    private const string _referencePackVersion = "0.2.0";
    private const string _referencePackSha256 = "D31736058749597DBFB94BD9D7EFFDC56D19E8E56BC002E1E7450A0AA934518C";
    private const string _referenceSourceId = "source:srd-5.2.1";
    private const string _referenceSourceName = "SRD 5.2.1";
    private const string _f05PackId = "srd-5.2.1-f05";
    private const string _f05FighterElementId = "srd521:class:fighter";

    private static readonly IReadOnlyDictionary<string, Func<JsonElement, IElementProperty>> _elementDeclarationHandlers =
        RegisterHandlers(
            ("ability", ParseAbility));

    private static readonly IReadOnlyDictionary<string, Func<JsonElement, IElementProperty>> _propertyHandlers =
        RegisterHandlers(
            ("armor", ParseArmor),
            ("weapon", ParseWeapon),
            ("weapon-v2", WeaponProfileProperty.Parse),
            ("hand-positions", HandPositionsProperty.Parse),
            ("ammunition", AmmunitionProperty.Parse),
            ("weapon-mastery", ParseWeaponMastery),
            ("standard-array", ParseStandardArray),
            ("starting-package", ParseStartingPackage),
            ("tool-proficiency", ParseToolProficiency),
            ("feat-definition", FeatDefinitionProperty.Parse),
            ("fighter-advancement", FighterAdvancementProperty.Parse));

    private static readonly IReadOnlyDictionary<string, Func<JsonElement, ContentRule>> _ruleHandlers =
        RegisterHandlers(
            ("grant", ParseGrantRule),
            ("selection", ParseSelectionRule),
            ("statistic", ParseStatisticRule));

    private static readonly IReadOnlyDictionary<string, Func<JsonElement, SheetValue>> _sheetValueHandlers =
        RegisterHandlers(
            ("text", ParseTextValue),
            ("element-name", ParseElementNameValue));

    /// <summary>
    /// Loads a strict shared document; unsupported DND5E5 declarations fail rather than being ignored.
    /// </summary>
    /// <param name="document">The common validated content document.</param>
    public ContentPack(ContentPackDocument document)
    {
        if (document.RulesetId != "DND5E5")
        {
            throw Invalid();
        }

        document.ValidateInterpretationEnvelope();
        var isReferencePackIdentity = document.Id == _referencePackId && document.Version == _referencePackVersion;
        // Interpretation alone does not register a binding or establish its trusted digest.
        var isF05PackIdentity = document.Id == _f05PackId && document.Version is "1.0.0" or "1.1.0" or "1.2.0" or "1.3.0";
        var isF05SuccessorIdentity = document.Id == _f05PackId && document.Version is "1.1.0" or "1.2.0" or "1.3.0";
        var isF05WeaponSuccessor = document.Id == _f05PackId && document.Version is "1.2.0" or "1.3.0";
        if (isReferencePackIdentity && document.RawPackSha256 != _referencePackSha256)
        {
            throw new InvalidOperationException("The published reference content identity has conflicting bytes.");
        }

        PackId = document.Id;
        Version = document.Version;
        RawPackSha256 = document.RawPackSha256;
        var sources = document.Sources.ToDictionary(source => source.Id, StringComparer.Ordinal);
        if (isReferencePackIdentity)
        {
            sources.Add(_referenceSourceId, new(_referenceSourceId, _referenceSourceName));
        }

        var elementIndexBuilder = new ContentElementIndex<ContentElement>.Builder();
        foreach (var commonElement in document.Elements.Values)
        {
            var raw = commonElement.RawElement;
            var optionDefault = OptionalBoolean(raw, "optionDefault");
            if (optionDefault is not null && commonElement.Type != "rule")
            {
                throw Invalid();
            }

            var characterOptions = Array.Empty<CharacterOptionGroupDefinition>();
            if (raw.TryGetProperty("characterOptions", out var optionGroups))
            {
                if (commonElement.Type != "character")
                {
                    throw Invalid();
                }

                characterOptions = ParseCharacterOptions(optionGroups);
            }

            var requirement = raw.TryGetProperty("requirement", out var declaredRequirement)
                ? ParseRequirement(declaredRequirement)
                : null;

            var properties = new List<IElementProperty>();
            foreach (var declaration in _elementDeclarationHandlers)
            {
                if (raw.TryGetProperty(declaration.Key, out var value))
                {
                    properties.Add(declaration.Value(value));
                }
            }
            if (raw.TryGetProperty("properties", out var namedParts)
                && namedParts.ValueKind == JsonValueKind.Object)
            {
                var parsedProperties = commonElement.Components.OfType<IElementProperty>().ToArray();
                if (namedParts.EnumerateObject().Count() != parsedProperties.Length)
                {
                    throw new InvalidOperationException("DND5E5 named properties have missing or mismatched parsed components.");
                }

                foreach (var part in namedParts.EnumerateObject())
                {
                    if (part.Name != "spell" || commonElement.Type != "spell"
                        || commonElement.GetComponent<SpellDefinitionComponent>() is not { } spell)
                    {
                        throw new InvalidOperationException("DND5E5 spell properties require a parsed spell component on a spell Element.");
                    }

                    properties.Add(spell);
                }
            }
            else if (raw.TryGetProperty("properties", out var parts))
            {
                if (parts.ValueKind != JsonValueKind.Array)
                {
                    throw Invalid();
                }

                foreach (var part in parts.EnumerateArray())
                {
                    var property = ParseProperty(part);
                    if (property is FighterAdvancementProperty
                        && (!isF05PackIdentity || commonElement.Id != _f05FighterElementId
                            || commonElement.Type != "class"))
                    {
                        throw Invalid();
                    }
                    if (property is FeatDefinitionProperty && !isF05SuccessorIdentity)
                    {
                        throw Invalid();
                    }
                    if (property is ToolProficiencyProperty
                        && (!isF05SuccessorIdentity || commonElement.Type is not ("tool" or "gaming-set")))
                    {
                        throw Invalid();
                    }
                    if (property is WeaponProfileProperty or AmmunitionProperty
                        && (!isF05WeaponSuccessor || commonElement.Type != "item"))
                    {
                        throw Invalid();
                    }
                    if (property is HandPositionsProperty
                        && (!isF05WeaponSuccessor || commonElement.Type != "species"
                            || commonElement.Id != "srd521:species:human"))
                    {
                        throw Invalid();
                    }

                    properties.Add(property);
                }
            }

            if (properties.GroupBy(property => property.GetType()).Any(group => group.Count() > 1))
            {
                throw Invalid();
            }
            if (properties.OfType<WeaponProperty>().Any()
                && (isF05WeaponSuccessor || properties.OfType<WeaponProfileProperty>().Any()))
            {
                throw Invalid();
            }
            if (properties.OfType<AmmunitionProperty>().Any()
                && (properties.OfType<WeaponProperty>().Any() || properties.OfType<WeaponProfileProperty>().Any()))
            {
                throw Invalid();
            }

            if (!raw.TryGetProperty("rules", out var rawRules) || rawRules.ValueKind != JsonValueKind.Array)
            {
                throw Invalid();
            }

            var rules = rawRules.EnumerateArray().Select(ParseRule).ToArray();
            if (rules.Select(rule => rule.Id).Distinct(StringComparer.Ordinal).Count() != rules.Length)
            {
                throw Invalid();
            }
            if (properties.OfType<ToolProficiencyProperty>().Any() && rules.Length != 0)
            {
                throw Invalid();
            }

            var entries = new List<SheetEntry>();
            var values = new Dictionary<string, SheetValue>(StringComparer.Ordinal);
            if (raw.TryGetProperty("sheet", out var sheet))
            {
                Fields(sheet, "entries", "values");
                if (sheet.TryGetProperty("values", out var declaredValues))
                {
                    foreach (var value in declaredValues.EnumerateObject())
                    {
                        if (!System.Text.RegularExpressions.Regex.IsMatch(value.Name, "^[a-z][a-z0-9-]*$"))
                        {
                            throw Invalid();
                        }

                        var binding = value.Value;
                        if (binding.ValueKind == JsonValueKind.Object)
                        {
                            var kind = Text(binding, "kind");
                            if (!_sheetValueHandlers.TryGetValue(kind, out var handler))
                            {
                                throw Invalid();
                            }

                            values.Add(value.Name, handler(binding));
                        }
                        else
                        {
                            var expression = binding.ValueKind == JsonValueKind.Number ? binding.GetInt32().ToString(CultureInfo.InvariantCulture) : binding.GetString() ?? throw Invalid();
                            _ = NumericExpression.Parse(expression);
                            values.Add(value.Name, new("numeric", expression));
                        }
                    }
                }
                var entryIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var entry in sheet.GetProperty("entries").EnumerateArray())
                {
                    Fields(entry, "id", "name", "description", "usage");
                    if (!entryIds.Add(Text(entry, "id")))
                    {
                        throw Invalid();
                    }

                    entries.Add(new(Optional(entry, "name") ?? Text(raw, "name"), Optional(entry, "description"), Optional(entry, "usage"), Text(entry, "id")));
                }
            }
            var sourceId = commonElement.SourceId ?? (isReferencePackIdentity ? _referenceSourceId : null);
            var element = new ContentElement(commonElement.Id, commonElement.Name, commonElement.Type,
                commonElement.GetComponent<ContentDescriptionComponent>()?.Text, sourceId, Array.AsReadOnly(rules),
                properties.AsReadOnly(),
                entries.AsReadOnly(), new System.Collections.ObjectModel.ReadOnlyDictionary<string, SheetValue>(values),
                requirement, Array.AsReadOnly(characterOptions), optionDefault);
            ValidateText(element.Description, null);
            foreach (var entry in entries)
            {
                ValidateText(entry.Name, values);
                ValidateText(entry.Description, values);
                ValidateText(entry.Usage, values);
            }
            if (!elementIndexBuilder.TryAdd(element.Id, element))
            {
                throw Invalid();
            }
        }
        var elements = elementIndexBuilder.Build();
        if (isF05PackIdentity
            && (!elements.TryGetValue(_f05FighterElementId, out var fighter)
                || fighter.Type != "class"
                || fighter.Properties.OfType<FighterAdvancementProperty>().Count() != 1
                || elements.Values.SelectMany(element => element.Properties)
                    .OfType<FighterAdvancementProperty>().Count() != 1))
        {
            throw Invalid();
        }
        if (isF05WeaponSuccessor)
        {
            var requiredUses = new Dictionary<string, (string Id, string Mode, string Delivery, int Hands)[]>(StringComparer.Ordinal)
            {
                ["srd521:item:greatsword"] = [("melee", "melee", "melee", 2)],
                ["srd521:item:flail"] = [("melee", "melee", "melee", 1)],
                ["srd521:item:javelin"] = [("melee", "melee", "melee", 1), ("thrown", "ranged", "thrown", 1)],
                ["srd521:item:spear"] = [("melee-one", "melee", "melee", 1), ("melee-two", "melee", "melee", 2),
                    ("thrown", "ranged", "thrown", 1)],
                ["srd521:item:shortbow"] = [("ranged", "ranged", "ammunition", 2)]
            };
            foreach (var (id, uses) in requiredUses)
            {
                if (!elements.TryGetValue(id, out var item) || item.Type != "item"
                    || item.Property<WeaponProfileProperty>() is not { } profile
                    || uses.Any(required => !profile.Uses.Any(use => use.Id == required.Id && use.Mode == required.Mode
                        && use.Delivery == required.Delivery && use.Hands == required.Hands)))
                {
                    throw Invalid();
                }
            }
            if (!elements.TryGetValue("srd521:species:human", out var human)
                || human.Type != "species" || human.Property<HandPositionsProperty>() is null)
            {
                throw Invalid();
            }
            foreach (var name in new[] { "spear", "shortbow" })
            {
                if (!elements.TryGetValue($"srd521:mastery:{name}", out var mastery)
                    || mastery.Type != "mastery"
                    || mastery.Property<WeaponMasteryProperty>()?.WeaponId != $"srd521:item:{name}")
                {
                    throw Invalid();
                }
            }
            if (document.Version == "1.3.0")
            {
                ValidateFighterContentSuccessor(elements);
            }
        }

        if (elements.Values.SelectMany(element => element.Properties.OfType<AbilityProperty>())
            .GroupBy(ability => ability.Prefix, StringComparer.Ordinal).Any(group => group.Count() > 1))
        {
            throw Invalid();
        }

        var abilityPrefixes = elements.Values.SelectMany(element => element.Properties.OfType<AbilityProperty>())
            .Select(ability => ability.Prefix).ToHashSet(StringComparer.Ordinal);
        foreach (var element in elements.Values)
        {
            element.Property<FeatDefinitionProperty>()?.ValidateReferences(element.Type, elements);
            ValidateRequirementReferences(element.Requirement, abilityPrefixes, elements);
            var offeredOptionIds = new HashSet<string>(StringComparer.Ordinal);
            var offeredOptionTargets = new HashSet<string>(StringComparer.Ordinal);
            if (element.CharacterOptions.SelectMany(group => group.Offers).Any(offer =>
                    !offeredOptionIds.Add(offer.Id) || !offeredOptionTargets.Add(offer.TargetElementId)))
            {
                throw Invalid();
            }

            foreach (var offer in element.CharacterOptions.SelectMany(group => group.Offers))
            {
                if (!elements.TryGetValue(offer.TargetElementId, out var target) || target.Type != "rule")
                {
                    throw Invalid();
                }
            }

            if (element.CharacterOptions.SelectMany(group => group.Offers).Any())
            {
                if (element.Id.Contains('/'))
                {
                    throw Invalid();
                }

                var visited = new HashSet<string>(StringComparer.Ordinal);
                void ValidateOptionPaths(ContentElement optionElement)
                {
                    if (!visited.Add(optionElement.Id))
                    {
                        return;
                    }

                    foreach (var rule in optionElement.Rules)
                    {
                        if (rule.Id.Contains('/'))
                        {
                            throw Invalid();
                        }

                        if (rule.Kind == "grant" && elements.TryGetValue(rule.Target!, out var granted))
                        {
                            ValidateOptionPaths(granted);
                        }
                        else if (rule.Kind == "selection")
                        {
                            foreach (var candidate in elements.Values.Where(candidate => Matches(rule, candidate)))
                            {
                                if (candidate.Id.Contains('/'))
                                {
                                    throw Invalid();
                                }

                                ValidateOptionPaths(candidate);
                            }
                        }
                    }
                }

                foreach (var offer in element.CharacterOptions.SelectMany(group => group.Offers))
                {
                    ValidateOptionPaths(elements[offer.TargetElementId]);
                }
            }

            foreach (var rule in element.Rules)
            {
                ValidateRequirementReferences(rule.Requirement, abilityPrefixes, elements);
                if (rule.Kind == "grant" && !elements.ContainsKey(rule.Target!))
                {
                    throw Invalid();
                }

                if (rule.OptionIds.Any(id => !elements.ContainsKey(id)))
                {
                    throw Invalid();
                }

                if (rule.Kind == "selection" && !elements.Values.Any(candidate => Matches(rule, candidate)))
                {
                    throw Invalid();
                }
            }
            if (element.Property<PackageProperty>() is { } package)
            {
                foreach (var item in package.Items)
                {
                    if (item.Target is not null && !elements.ContainsKey(item.Target))
                    {
                        throw Invalid();
                    }
                }
            }

            if (element.Property<WeaponMasteryProperty>() is { } mastery
                && (!elements.TryGetValue(mastery.WeaponId, out var weaponDefinition)
                    || (weaponDefinition.Property<WeaponProperty>() is null
                        && weaponDefinition.Property<WeaponProfileProperty>() is null)))
            {
                throw Invalid();
            }
            if (element.Property<WeaponProfileProperty>() is { } profile)
            {
                foreach (var use in profile.Uses)
                {
                    if (use.Abilities.Any(ability => !abilityPrefixes.Contains(ability))
                        || (use.AmmunitionItemId is not null
                            && (!elements.TryGetValue(use.AmmunitionItemId, out var ammunition)
                                || ammunition.Type != "item" || ammunition.Property<AmmunitionProperty>() is null)))
                    {
                        throw Invalid();
                    }
                }
            }

            foreach (var value in element.SheetValues.Values.Where(value => value.Kind == "element-name"))
            {
                if (!elements.ContainsKey(value.Value))
                {
                    throw Invalid();
                }
            }
        }
        var targets = elements.Values.SelectMany(element => element.Rules).Where(rule => rule.Kind == "statistic").Select(rule => rule.Target!)
            .Concat(elements.Values.SelectMany(element => element.Properties.OfType<AbilityProperty>()
                .SelectMany(ability => new[] { $"{ability.Prefix}.score", $"{ability.Prefix}.modifier" }))).ToHashSet(StringComparer.Ordinal);
        foreach (var element in elements.Values)
        {
            var expressions = element.Rules.Where(rule => rule.Kind == "statistic").Select(rule => rule.Value!)
                .Concat(element.Properties.OfType<AbilityProperty>().Select(ability => ability.Modifier))
                .Concat(element.SheetValues.Values.Where(value => value.Kind == "numeric").Select(value => value.Value));
            foreach (var expression in expressions)
            {
                if (NumericExpression.References(expression).Any(reference => !targets.Contains(reference)))
                {
                    throw Invalid();
                }
            }

            if (element.Property<WeaponProperty>() is { } weapon && !targets.Contains($"{weapon.Ability}.modifier"))
            {
                throw Invalid();
            }
        }
        // Validate every grant and possible selection edge at the typed load boundary.
        // A completed node can be shared by multiple branches without being a cycle.
        var completed = new HashSet<string>(StringComparer.Ordinal);
        var ancestry = new HashSet<string>(StringComparer.Ordinal);
        void Visit(string id)
        {
            if (completed.Contains(id))
            {
                return;
            }
            if (!ancestry.Add(id))
            {
                throw Invalid();
            }

            foreach (var rule in elements[id].Rules)
            {
                if (rule.Kind == "grant")
                {
                    Visit(rule.Target!);
                }
                else if (rule.Kind == "selection")
                {
                    foreach (var option in elements.Values.Where(candidate => Matches(rule, candidate)))
                    {
                        Visit(option.Id);
                    }
                }
            }
            ancestry.Remove(id);
            completed.Add(id);
        }
        foreach (var element in elements.Values)
        {
            Visit(element.Id);
        }

        Sources = new System.Collections.ObjectModel.ReadOnlyDictionary<string, SourceDocument>(sources);
        Elements = elements;
    }

    private static void ValidateFighterContentSuccessor(IReadOnlyDictionary<string, ContentElement> elements)
    {
        var required = new (string Name, string Mastery)[]
        {
            ("greatsword", "Graze"), ("flail", "Sap"), ("javelin", "Slow"),
            ("spear", "Sap"), ("shortbow", "Vex"), ("greatclub", "Push"),
            ("mace", "Sap"), ("greataxe", "Cleave"), ("maul", "Topple")
        };
        var fighter = elements[_f05FighterElementId];
        var selection = fighter.Rules.SingleOrDefault(rule => rule.Id == "masteries" && rule.Kind == "selection");
        if (selection is null)
        {
            throw Invalid();
        }
        foreach (var (name, masteryName) in required)
        {
            var itemId = $"srd521:item:{name}";
            if (!elements.TryGetValue(itemId, out var item) || item.Type != "item"
                || item.SourceId != _referenceSourceId
                || item.Property<WeaponProfileProperty>() is not { } profile || profile.Mastery != masteryName
                || !elements.TryGetValue($"srd521:mastery:{name}", out var mastery)
                || mastery.Type != "mastery" || mastery.SourceId != _referenceSourceId
                || mastery.Property<WeaponMasteryProperty>()?.WeaponId != itemId
                || !Matches(selection, mastery))
            {
                throw Invalid();
            }
        }
        var choices = elements.Values.Where(candidate => Matches(selection, candidate))
            .Select(candidate => candidate.Property<WeaponMasteryProperty>()?.WeaponId).ToArray();
        if (choices.Length < 7 || choices.Any(string.IsNullOrEmpty)
            || choices.Distinct(StringComparer.Ordinal).Count() != choices.Length)
        {
            throw Invalid();
        }
        var added = new (string Name, string Training, string Damage, string DamageType, int Hands, string[] Traits)[]
        {
            ("greatclub", "simple", "1d8", "bludgeoning", 2, ["two-handed"]),
            ("mace", "simple", "1d6", "bludgeoning", 1, []),
            ("greataxe", "martial", "1d12", "slashing", 2, ["heavy", "two-handed"]),
            ("maul", "martial", "2d6", "bludgeoning", 2, ["heavy", "two-handed"])
        };
        foreach (var (name, training, damage, damageType, hands, traits) in added)
        {
            var profile = elements[$"srd521:item:{name}"].Property<WeaponProfileProperty>()!;
            if (profile.Classification != "melee" || profile.TrainingCategory != training
                || !profile.Traits.SequenceEqual(traits, StringComparer.Ordinal)
                || profile.Uses is not [var use] || use.Id != "melee" || use.Mode != "melee"
                || use.Delivery != "melee" || !use.Abilities.SequenceEqual(["strength"], StringComparer.Ordinal)
                || use.Damage != damage || use.DamageType != damageType || use.Hands != hands || use.ReachFeet != 5)
            {
                throw Invalid();
            }
        }
    }

    /// <summary>
    /// Gets the exact pack identifier from the shared document.
    /// </summary>
    public string PackId { get; }

    /// <summary>
    /// Gets the exact semantic version string from the shared document.
    /// </summary>
    public string Version { get; }

    /// <summary>
    /// Gets the SHA-256 digest of the original bytes interpreted into this immutable pack.
    /// </summary>
    public string RawPackSha256 { get; }

    /// <summary>
    /// Gets the immutable publication Source index for the exact interpreted pack.
    /// </summary>
    public IReadOnlyDictionary<string, SourceDocument> Sources { get; }

    /// <summary>
    /// Gets validated definitions by stable identity.
    /// </summary>
    public IReadOnlyDictionary<string, ContentElement> Elements { get; }

    internal void ValidateCharacterRoot(string characterElementId)
    {
        if (Sources.Count == 0)
        {
            throw new InvalidOperationException("The pinned D&D content does not support Source-aware Character building.");
        }

        if (!Elements.TryGetValue(characterElementId, out var character) || character.Type != "character")
        {
            throw Invalid();
        }
    }

    /// <summary>
    /// Matches explicitly declared identities or type labels, never display names.
    /// </summary>
    public static bool Matches(ContentRule selection, ContentElement element)
    {
        return selection.OptionIds.Contains(element.Id, StringComparer.Ordinal) || selection.OptionType == element.Type;
    }

    private static ContentRule ParseRule(JsonElement raw)
    {
        var kind = Text(raw, "kind");
        if (!_ruleHandlers.TryGetValue(kind, out var handler))
        {
            throw Invalid();
        }

        return handler(raw);
    }

    private static ContentRule ParseGrantRule(JsonElement raw)
    {
        Fields(raw, "id", "kind", "target", "options", "count", "operation", "value", "requirement");
        var requirement = raw.TryGetProperty("requirement", out var declaredRequirement)
            ? ParseRequirement(declaredRequirement)
            : null;
        return new(Text(raw, "id"), "grant", Text(raw, "target"), null, Array.Empty<string>(),
            Count(raw), null, false, requirement);
    }

    private static ContentRule ParseSelectionRule(JsonElement raw)
    {
        Fields(raw, "id", "kind", "target", "options", "count", "operation", "value", "requirement");
        var requirement = raw.TryGetProperty("requirement", out var declaredRequirement)
            ? ParseRequirement(declaredRequirement)
            : null;
        var options = raw.GetProperty("options");
        Fields(options, "type", "ids");
        var optionType = Optional(options, "type");
        var optionIds = options.TryGetProperty("ids", out var ids)
            ? ids.EnumerateArray().Select(id => id.GetString() ?? throw Invalid()).ToArray()
            : Array.Empty<string>();
        if ((optionType is null) == (optionIds.Length == 0))
        {
            throw Invalid();
        }

        return new(Text(raw, "id"), "selection", null, optionType, Array.AsReadOnly(optionIds),
            Count(raw), null, false, requirement);
    }

    private static ContentRule ParseStatisticRule(JsonElement raw)
    {
        Fields(raw, "id", "kind", "target", "options", "count", "operation", "value", "requirement");
        var subject = raw.GetProperty("target");
        Fields(subject, "subject", "statistic");
        if (Text(subject, "subject") != "character" || Text(raw, "operation") != "increase")
        {
            throw Invalid();
        }

        var target = Text(subject, "statistic");
        var number = raw.GetProperty("value");
        var value = number.ValueKind == JsonValueKind.Number
            ? number.GetInt32().ToString(CultureInfo.InvariantCulture) : number.GetString() ?? throw Invalid();
        _ = NumericExpression.Parse(value);
        var armor = false;
        if (raw.TryGetProperty("requirement", out var requirement))
        {
            Fields(requirement, "subject", "fact", "is");
            if (Text(requirement, "subject") != "character"
                || Text(requirement, "fact") != "wearing-armor" || !requirement.GetProperty("is").GetBoolean())
            {
                throw Invalid();
            }

            armor = true;
        }

        return new(Text(raw, "id"), "statistic", target, null, Array.Empty<string>(),
            Count(raw), value, armor);
    }

    private static RequirementDeclaration ParseRequirement(JsonElement raw)
    {
        if (raw.ValueKind != JsonValueKind.Object)
        {
            throw Invalid();
        }

        if (raw.TryGetProperty("abilityInput", out _))
        {
            Fields(raw, "subject", "abilityInput", "atLeast");
            if (Text(raw, "subject") != "character")
            {
                throw Invalid();
            }

            return new AbilityInputRequirement(Text(raw, "abilityInput"), Int32(raw, "atLeast"));
        }

        if (raw.TryGetProperty("statistic", out _))
        {
            Fields(raw, "subject", "statistic", "atLeast");
            if (Text(raw, "subject") != "character")
            {
                throw Invalid();
            }

            return new StatisticValueRequirement(Text(raw, "statistic"), Int32(raw, "atLeast"));
        }

        throw Invalid();
    }

    private static void ValidateRequirementReferences(RequirementDeclaration? requirement,
        IReadOnlySet<string> abilityPrefixes, IReadOnlyDictionary<string, ContentElement> elements)
    {
        switch (requirement)
        {
            case AbilityInputRequirement abilityInput when !abilityPrefixes.Contains(abilityInput.AbilityPrefix):
                throw Invalid();
            case StatisticValueRequirement statistic when !IsKnownStatistic(statistic.StatisticId, elements):
                throw Invalid();
        }
    }

    private static bool IsKnownStatistic(string statisticId, IReadOnlyDictionary<string, ContentElement> elements)
    {
        return elements.Values.SelectMany(element => element.Rules)
                   .Any(rule => rule.Kind == "statistic" && rule.Target == statisticId)
               || elements.Values.SelectMany(element => element.Properties.OfType<AbilityProperty>())
                   .Any(ability => statisticId == $"{ability.Prefix}.score"
                                   || statisticId == $"{ability.Prefix}.modifier");
    }

    private static CharacterOptionGroupDefinition[] ParseCharacterOptions(JsonElement declaration)
    {
        if (declaration.ValueKind != JsonValueKind.Array)
        {
            throw Invalid();
        }

        var groups = new List<CharacterOptionGroupDefinition>();
        var groupIds = new HashSet<string>(StringComparer.Ordinal);
        var offerIds = new HashSet<string>(StringComparer.Ordinal);
        var targetIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in declaration.EnumerateArray())
        {
            Fields(group, "id", "name", "offers");
            var groupId = Text(group, "id");
            var groupName = Text(group, "name");
            if (!groupIds.Add(groupId) || !group.TryGetProperty("offers", out var rawOffers)
                || rawOffers.ValueKind != JsonValueKind.Array || string.IsNullOrWhiteSpace(groupId)
                || string.IsNullOrWhiteSpace(groupName))
            {
                throw Invalid();
            }

            var offers = new List<CharacterOptionOfferDefinition>();
            foreach (var rawOffer in rawOffers.EnumerateArray())
            {
                Fields(rawOffer, "id", "target", "defaultEnabled");
                var offerId = Text(rawOffer, "id");
                var targetId = Text(rawOffer, "target");
                if (offerId.Contains('/')
                    || string.IsNullOrWhiteSpace(offerId)
                    || !offerIds.Add(offerId)
                    || !targetIds.Add(targetId))
                {
                    throw Invalid();
                }

                offers.Add(new(offerId, targetId, OptionalBoolean(rawOffer, "defaultEnabled")));
            }

            groups.Add(new(groupId, groupName, Array.AsReadOnly(offers.ToArray())));
        }

        return groups.ToArray();
    }

    private static bool? OptionalBoolean(JsonElement raw, string property)
    {
        if (!raw.TryGetProperty(property, out var value))
        {
            return null;
        }

        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw Invalid();
        }

        return value.GetBoolean();
    }

    private static int Int32(JsonElement raw, string property)
    {
        if (!raw.TryGetProperty(property, out var value)
            || value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt32(out var result))
        {
            throw Invalid();
        }

        return result;
    }

    private static int Count(JsonElement raw)
    {
        var count = raw.TryGetProperty("count", out var countValue) ? countValue.GetInt32() : 1;
        if (count is < 1 or > 20)
        {
            throw Invalid();
        }

        return count;
    }

    private static IElementProperty ParseProperty(JsonElement raw)
    {
        var kind = Text(raw, "kind");
        if (!_propertyHandlers.TryGetValue(kind, out var handler))
        {
            throw Invalid();
        }

        return handler(raw);
    }

    private static IElementProperty ParseAbility(JsonElement raw)
    {
        Fields(raw, "prefix", "modifier", "defaultInput", "maximum");
        var prefix = Text(raw, "prefix");
        var defaultInput = raw.TryGetProperty("defaultInput", out var fallback) ? fallback.GetInt32() : (int?)null;
        var maximum = raw.TryGetProperty("maximum", out var limit) ? limit.GetInt32() : 20;
        if (!System.Text.RegularExpressions.Regex.IsMatch(prefix, "^[a-z][a-z0-9-]*$")
            || defaultInput is < 0 or > 30 || maximum is < 1 or > 30)
        {
            throw Invalid();
        }

        return new AbilityProperty(prefix, Text(raw, "modifier"), defaultInput, maximum);
    }

    private static IElementProperty ParseArmor(JsonElement raw)
    {
        Fields(raw, "kind", "armorClass");
        var armorClass = raw.GetProperty("armorClass").GetInt32();
        if (armorClass is < 1 or > 30)
        {
            throw Invalid();
        }

        return new ArmorProperty(armorClass);
    }

    private static IElementProperty ParseWeapon(JsonElement raw)
    {
        Fields(raw, "kind", "ability", "damage", "damageType", "mastery");
        var damage = Text(raw, "damage");
        if (!System.Text.RegularExpressions.Regex.IsMatch(damage, @"^[1-9][0-9]?d(?:4|6|8|10|12)$"))
        {
            throw Invalid();
        }

        return new WeaponProperty(Text(raw, "ability"), damage, Text(raw, "damageType"), Text(raw, "mastery"));
    }

    private static IElementProperty ParseWeaponMastery(JsonElement raw)
    {
        Fields(raw, "kind", "weapon");
        return new WeaponMasteryProperty(Text(raw, "weapon"));
    }

    private static IElementProperty ParseToolProficiency(JsonElement raw)
    {
        Fields(raw, "kind");
        if (raw.EnumerateObject().Count() != 1 || Text(raw, "kind") != "tool-proficiency")
        {
            throw Invalid();
        }

        return new ToolProficiencyProperty();
    }

    private static IElementProperty ParseStandardArray(JsonElement raw)
    {
        Fields(raw, "kind", "values");
        var values = raw.GetProperty("values").EnumerateArray().Select(value => value.GetInt32()).ToArray();
        if (values.Length != 6 || values.Any(value => value is < 3 or > 20))
        {
            throw Invalid();
        }

        return new StandardArrayProperty(Array.AsReadOnly(values));
    }

    private static IElementProperty ParseStartingPackage(JsonElement raw)
    {
        Fields(raw, "kind", "gold", "items");
        var gold = raw.GetProperty("gold").GetInt32();
        if (gold < 0)
        {
            throw Invalid();
        }

        var items = raw.GetProperty("items").EnumerateArray().Select(item =>
        {
            Fields(item, "target", "targetSelection", "quantity");
            var target = Optional(item, "target");
            var selection = Optional(item, "targetSelection");
            var quantity = item.GetProperty("quantity").GetInt32();
            if ((target is null) == (selection is null) || quantity < 1)
            {
                throw Invalid();
            }

            return new PackageItem(target, selection, quantity);
        }).ToArray();
        return new PackageProperty(gold, Array.AsReadOnly(items));
    }

    private static SheetValue ParseTextValue(JsonElement raw)
    {
        Fields(raw, "kind", "value");
        return new("text", Text(raw, "value"));
    }

    private static SheetValue ParseElementNameValue(JsonElement raw)
    {
        Fields(raw, "kind", "target");
        return new("element-name", Text(raw, "target"));
    }

    private static IReadOnlyDictionary<string, THandler> RegisterHandlers<THandler>(
        params (string Key, THandler Handler)[] handlers)
    {
        var registrations = new Dictionary<string, THandler>(StringComparer.Ordinal);
        foreach (var (key, handler) in handlers)
        {
            if (!registrations.TryAdd(key, handler))
            {
                throw new InvalidOperationException("A Ruleset content declaration is registered more than once.");
            }
        }

        return new System.Collections.ObjectModel.ReadOnlyDictionary<string, THandler>(registrations);
    }

    private static void Fields(JsonElement raw, params string[] names)
    {
        if (raw.ValueKind != JsonValueKind.Object || raw.EnumerateObject().Any(property => !names.Contains(property.Name, StringComparer.Ordinal)))
        {
            throw Invalid();
        }
    }
    private static void ValidateText(string? text, IReadOnlyDictionary<string, SheetValue>? values)
    {
        if (text is null)
        {
            return;
        }

        if (System.Text.RegularExpressions.Regex.IsMatch(text, @"<[^>]*>|!\[|(?m)^\s*:::|javascript\s*:|data\s*:", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        {
            throw Invalid();
        }

        var placeholders = System.Text.RegularExpressions.Regex.Matches(text, @"\{\{([a-z][a-z0-9-]*)\}\}");
        if (placeholders.Any(match => values is null || !values.ContainsKey(match.Groups[1].Value))
            || System.Text.RegularExpressions.Regex.Replace(text, @"\{\{([a-z][a-z0-9-]*)\}\}", "").Contains("{{", StringComparison.Ordinal))
        {
            throw Invalid();
        }
    }
    private static string Text(JsonElement raw, string field)
    {
        return Optional(raw, field) ?? throw Invalid();
    }

    private static string? Optional(JsonElement raw, string field)
    {
        return raw.TryGetProperty(field, out var value) && value.GetString() is { Length: > 0 } text ? text : null;
    }

    private static InvalidOperationException Invalid()
    {
        return new("The D&D mechanics content contains an unsupported or invalid declaration.");
    }
}

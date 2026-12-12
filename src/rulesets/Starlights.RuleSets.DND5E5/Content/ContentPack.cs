using System.Globalization;
using System.Text.Json;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Content.Components;
using Starlights.RuleSets.Core.Content.Rules;
using Starlights.RuleSets.Core.Content.Rules.Grant;
using Starlights.RuleSets.Core.Content.Rules.Selection;
using Starlights.RuleSets.Core.Content.Rules.Statistic;
using Starlights.RuleSets.DND5E5.Content.Spells;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.Core.Progression;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// Parses and validates the reference build's explicit, non-executable content subset.
/// </summary>
public sealed class ContentPack
{
    /// <summary>Gets the registry used to compile mechanics for this interpreted pack.</summary>
    public DndMechanicRegistry Mechanics { get; }

    private const string _referencePackId = "srd-5.2.1";
    private const string _referencePackVersion = "0.2.0";
    private const string _referencePackSha256 = "D31736058749597DBFB94BD9D7EFFDC56D19E8E56BC002E1E7450A0AA934518C";
    private const string _referenceSourceId = "source:srd-5.2.1";
    private const string _referenceSourceName = "SRD 5.2.1";
    private static readonly IReadOnlyDictionary<string, Func<JsonElement, IElementProperty>> _elementDeclarationHandlers =
        RegisterHandlers(
            ("ability", ParseAbility));

    private static readonly IReadOnlyDictionary<string, Func<JsonElement, IElementProperty>> _propertyHandlers =
        RegisterHandlers(
            ("armor", ParseArmor),
            ("item-role", ItemRoleProperty.Parse),
            ("weapon", ParseWeapon),
            ("weapon-v2", WeaponProfileProperty.Parse),
            ("hand-positions", HandPositionsProperty.Parse),
            ("ammunition", AmmunitionProperty.Parse),
            ("weapon-mastery", ParseWeaponMastery),
            ("standard-array", ParseStandardArray),
            ("starting-package", ParseStartingPackage),
            ("tool-proficiency", ParseToolProficiency),
            ("feat-definition", FeatDefinitionProperty.Parse));

    private static readonly ContentRuleReaders _ruleReaders = new();

    private static readonly IReadOnlyDictionary<string, Func<JsonElement, SheetValue>> _sheetValueHandlers =
        RegisterHandlers(
            ("text", ParseTextValue),
            ("element-name", ParseElementNameValue));

    /// <summary>
    /// Loads a strict shared document; unsupported DND5E5 declarations fail rather than being ignored.
    /// </summary>
    /// <param name="document">The common validated content document.</param>
    public ContentPack(ContentPackDocument document)
        : this(document, DndMechanicRegistry.CreateDefault())
    {
    }

    /// <summary>Loads a strict document using an explicitly supplied immutable mechanic registry.</summary>
    public ContentPack(ContentPackDocument document, DndMechanicRegistry mechanics)
    {
        ArgumentNullException.ThrowIfNull(mechanics);
        Mechanics = mechanics;
        if (document.RulesetId != "DND5E5")
        {
            throw Invalid();
        }

        document.ValidateInterpretationEnvelope();
        var isReferencePackIdentity = document.Id == _referencePackId && document.Version == _referencePackVersion;
        // Interpretation alone does not register a binding or establish its trusted digest.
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
                foreach (var part in namedParts.EnumerateObject())
                {
                    IElementProperty property = part.Name switch
                    {
                        "spell" when commonElement.Type == "spell"
                            && commonElement.GetComponent<SpellDefinitionComponent>() is { } spell => spell,
                        "spell" when commonElement.Type != "spell" =>
                            throw new InvalidOperationException("DND5E5 spell properties require a parsed spell component on a spell Element."),
                        "progression" when commonElement.Type == "class"
                            && commonElement.GetComponent<ProgressionComponent>() is { } progression =>
                                new ProgressionProperty(progression.Declaration),
                        "hitPointGain" when commonElement.GetComponent<HitPointGainComponent>() is { } gain => gain,
                        "weaponProficiency" when commonElement.Type is "class" or "feature"
                            && commonElement.GetComponent<WeaponProficiencyProperty>() is { } weaponProficiency =>
                                weaponProficiency,
                        _ => throw new InvalidOperationException(
                            "DND5E5 named properties have missing or mismatched parsed components.")
                    };
                    properties.Add(property);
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
                    if (property is ToolProficiencyProperty
                        && commonElement.Type is not ("tool" or "gaming-set"))
                    {
                        throw Invalid();
                    }
                    if (property is WeaponProfileProperty or AmmunitionProperty
                        && commonElement.Type != "item")
                    {
                        throw Invalid();
                    }
                    if (property is WeaponProperty && commonElement.Type != "item")
                    {
                        throw Invalid();
                    }
                    if (property is ItemRoleProperty && commonElement.Type != "item")
                    {
                        throw Invalid();
                    }
                    if (property is HandPositionsProperty && commonElement.Type != "species")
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
                && properties.OfType<WeaponProfileProperty>().Any())
            {
                throw Invalid();
            }
            if (properties.OfType<AmmunitionProperty>().Any()
                && (properties.OfType<WeaponProperty>().Any() || properties.OfType<WeaponProfileProperty>().Any()))
            {
                throw Invalid();
            }

            var rules = ReadRules(commonElement);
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
                requirement, Array.AsReadOnly(characterOptions), optionDefault) { Tags = commonElement.Tags };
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

                if (rule.Kind == "selection"
                    && rule.Expression.ExplicitIds.FirstOrDefault(id => !elements.ContainsKey(id)) is { } missingId)
                {
                    throw new InvalidOperationException($"Selection references missing Element '{missingId}'.");
                }

                if (rule.Kind == "selection" && !elements.Values.Any(candidate => Matches(rule, candidate)))
                {
                    throw Invalid();
                }
                if (rule is SelectionContentRule { CountByProgression: not null } progressionSelection)
                {
                    var candidates = elements.Values.Where(candidate => Matches(progressionSelection, candidate)).ToArray();
                    if (candidates.Any(candidate => candidate.Type == "mastery"
                        || candidate.Property<WeaponMasteryProperty>() is not null))
                    {
                        var weapons = candidates.Select(candidate => candidate.Property<WeaponMasteryProperty>()?.WeaponId).ToArray();
                        if (candidates.Any(candidate => candidate.Type != "mastery")
                            || weapons.Any(string.IsNullOrWhiteSpace)
                            || weapons.Distinct(StringComparer.Ordinal).Count() != weapons.Length)
                        {
                            throw Invalid();
                        }
                    }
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
                && (element.Type != "mastery"
                    || !elements.TryGetValue(mastery.WeaponId, out var weaponDefinition)
                    || weaponDefinition.Type != "item"))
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
        // Only unconditional Grants are necessarily active. Conditional Grants and
        // Selection answers are checked against actual ancestry during traversal.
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
                if (rule.Kind == "grant" && rule.Requirement is null)
                {
                    Visit(rule.Target!);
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

    internal void ValidateWeaponAllocationContent(string characterElementId)
    {
        var bodies = Elements.Values
            .Where(element => element.Property<HandPositionsProperty>() is not null).ToArray();
        if (bodies is not [var body] || body.Type != "species"
            || body.Property<HandPositionsProperty>() is not { Positions.Count: 2 }
            || !Elements.TryGetValue(characterElementId, out var root) || root.Type != "character"
            || root.Rules.Count(rule => rule.Kind == "grant" && rule.Target == body.Id) != 1
            || !root.Rules.Any(rule => rule.Kind == "grant" && rule.Target == body.Id
                && rule.Requirement is null)
            || !Elements.Values.Any(element => element.Type == "item"
                && element.Property<ItemRoleProperty>()?.Role == "weapon"
                && element.Property<WeaponProfileProperty>() is not null))
        {
            throw Invalid();
        }

        foreach (var item in Elements.Values.Where(element => element.Type == "item"))
        {
            var role = item.Property<ItemRoleProperty>();
            var profile = item.Property<WeaponProfileProperty>();
            var armor = item.Property<ArmorProperty>();
            var legacyWeapon = item.Property<WeaponProperty>();
            var ammunition = item.Property<AmmunitionProperty>();
            if (role is null || legacyWeapon is not null)
            {
                throw new InvalidOperationException(
                    $"The D&D item '{item.Id}' has an unsupported weapon or equipment role.");
            }

            var supported = role.Role switch
            {
                "inventory-only" => profile is null && armor is null,
                "weapon" => profile is not null && armor is null && ammunition is null
                    && IsSupportedWeaponProfile(profile),
                "worn-armor" => profile is null && armor is not null && ammunition is null,
                _ => false
            };
            if (!supported)
            {
                throw Invalid();
            }
        }

        if (Elements.Values.Any(element => element.Type != "item"
                && (element.Property<ItemRoleProperty>() is not null
                    || element.Property<WeaponProfileProperty>() is not null))
            || Elements.Values.Where(element => element.Type == "item")
                .Any(item => item.Property<AmmunitionProperty>() is not null
                    && item.Property<ItemRoleProperty>()?.Role != "inventory-only"))
        {
            throw Invalid();
        }

        foreach (var element in Elements.Values)
        {
            if (element.Property<WeaponProficiencyProperty>() is { } proficiency
                && (element.Type is not ("class" or "feature")
                    || proficiency.Categories.Count == 0
                    || proficiency.Categories.Any(category => category is not ("simple" or "martial"))
                    || proficiency.Categories.Distinct(StringComparer.Ordinal).Count() != proficiency.Categories.Count))
            {
                throw Invalid();
            }

            if (element.Property<WeaponProfileProperty>() is { } weaponProfile)
            {
                foreach (var ammunitionId in weaponProfile.Uses.Select(use => use.AmmunitionItemId)
                    .Where(id => id is not null).Distinct(StringComparer.Ordinal))
                {
                    if (!Elements.TryGetValue(ammunitionId!, out var ammunitionItem)
                        || ammunitionItem.Type != "item"
                        || ammunitionItem.Property<AmmunitionProperty>() is null
                        || ammunitionItem.Property<ItemRoleProperty>()?.Role != "inventory-only")
                    {
                        throw Invalid();
                    }
                }
            }
        }
    }

    private bool IsSupportedWeaponProfile(WeaponProfileProperty profile)
    {
        var traits = profile.Traits.ToHashSet(StringComparer.Ordinal);
        if (profile.Classification == "melee" && profile.TrainingCategory is "simple" or "martial"
            && traits.IsSubsetOf(new HashSet<string>(["finesse", "light"], StringComparer.Ordinal))
            && profile.Uses is [var oneHanded]
            && oneHanded.Id == "melee" && oneHanded.Mode == "melee" && oneHanded.Delivery == "melee"
            && oneHanded.Hands == 1 && oneHanded.ReachFeet == 5 && oneHanded.RangeFeet is null
            && oneHanded.AmmunitionItemId is null
            && (oneHanded.Abilities.SequenceEqual(["strength"], StringComparer.Ordinal)
                || traits.Contains("finesse")
                && oneHanded.Abilities.ToHashSet(StringComparer.Ordinal).SetEquals(["strength", "dexterity"])))
        {
            return true;
        }

        if (profile.Classification == "melee" && profile.TrainingCategory == "martial"
            && traits.SetEquals(["heavy", "two-handed"])
            && profile.Uses is [var twoHanded]
            && twoHanded.Id == "melee" && twoHanded.Mode == "melee" && twoHanded.Delivery == "melee"
            && twoHanded.Hands == 2 && twoHanded.ReachFeet == 5 && twoHanded.RangeFeet is null
            && twoHanded.AmmunitionItemId is null
            && twoHanded.Abilities.SequenceEqual(["strength"], StringComparer.Ordinal))
        {
            return true;
        }

        if (profile.Classification == "melee" && profile.TrainingCategory == "simple"
            && traits.SetEquals(["thrown"])
            && profile.Uses is [var melee, var thrown]
            && melee.Id == "melee" && melee.Mode == "melee" && melee.Delivery == "melee"
            && melee.Hands == 1 && melee.ReachFeet == 5 && melee.RangeFeet is null
            && melee.AmmunitionItemId is null && melee.Abilities.SequenceEqual(["strength"], StringComparer.Ordinal)
            && thrown.Id == "thrown" && thrown.Mode == "ranged" && thrown.Delivery == "thrown"
            && thrown.Hands == 1 && thrown.ReachFeet is null && thrown.RangeFeet is { Normal: 30, Long: 120 }
            && thrown.AmmunitionItemId is null
            && thrown.Abilities.SequenceEqual(["strength"], StringComparer.Ordinal))
        {
            return true;
        }

        return profile.Classification == "ranged" && profile.TrainingCategory == "martial"
            && traits.SetEquals(["ammunition", "heavy", "two-handed"])
            && profile.Uses is [var bow]
            && bow.Id == "ranged" && bow.Mode == "ranged" && bow.Delivery == "ammunition"
            && bow.Hands == 2 && bow.ReachFeet is null && bow.RangeFeet is { Normal: 150, Long: 600 }
            && bow.AmmunitionItemId is not null
            && bow.Abilities.SequenceEqual(["dexterity"], StringComparer.Ordinal);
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
    /// Matches a Selection against a definition, never its display name.
    /// </summary>
    public static bool Matches(ContentRule selection, ContentElement element)
    {
        return selection.Expression.Matches(element.Id, element.Type, element.Tags);
    }

    /// <summary>
    /// Previews definitions in this interpreted pack without applying them or checking eligibility.
    /// </summary>
    public SelectionPreview PreviewSelection(SelectionExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var missing = expression.ExplicitIds.Distinct(StringComparer.Ordinal)
            .Where(id => !Elements.ContainsKey(id)).ToArray();
        var matches = missing.Length == 0
            ? Elements.Values.Where(element => expression.Matches(element.Id, element.Type, element.Tags))
                .Select(element => new SelectionPreviewMatch(element.Id, element.Name)).ToArray()
            : [];
        return new(PackId, Version, Array.AsReadOnly(matches), Array.AsReadOnly(missing));
    }

    private static ContentRule[] ReadRules(ContentElementDocument element)
    {
        try
        {
            return _ruleReaders.Read(element).Rules.Select(InterpretRule).ToArray();
        }
        catch (ContentRuleReadException exception)
        {
            throw new InvalidOperationException(
                "The D&D mechanics content contains an unsupported or invalid declaration.", exception);
        }
    }

    private static ContentRule InterpretRule(ContentRuleDefinition rule)
    {
        return rule switch
        {
            GrantRuleDefinition grant => InterpretGrantRule(grant),
            SelectionRuleDefinition selection => InterpretSelectionRule(selection),
            StatisticRuleDefinition statistic => InterpretStatisticRule(statistic),
            _ => throw Invalid()
        };
    }

    private static ContentRule InterpretGrantRule(GrantRuleDefinition rule)
    {
        var requirement = rule.Requirement is { } declaredRequirement
            ? ParseRequirement(declaredRequirement)
            : null;
        return new(rule.Id, rule.Kind, rule.Target, null, Array.Empty<string>(),
            null, false, requirement);
    }

    private static SelectionContentRule InterpretSelectionRule(SelectionRuleDefinition rule)
    {
        if (rule.Count is < 1 or > 20
            || rule.CountByProgression?.Thresholds.Any(threshold => threshold.Count is < 1 or > 20) == true)
        {
            throw Invalid();
        }

        var requirement = rule.Requirement is { } declaredRequirement
            ? ParseRequirement(declaredRequirement)
            : null;
        return new(rule.Id, rule.OptionType, rule.OptionIds, rule.Count, requirement)
        {
            Expression = rule.Expression,
            CountByProgression = rule.CountByProgression
        };
    }

    private static ContentRule InterpretStatisticRule(StatisticRuleDefinition rule)
    {
        if (rule.Subject != "character" || rule.Operation != "increase")
        {
            throw Invalid();
        }

        _ = NumericExpression.Parse(rule.Value);
        var armor = false;
        if (rule.Requirement is { } requirement)
        {
            Fields(requirement, "subject", "fact", "is");
            if (Text(requirement, "subject") != "character"
                || Text(requirement, "fact") != "wearing-armor" || !requirement.GetProperty("is").GetBoolean())
            {
                throw Invalid();
            }

            armor = true;
        }

        return new(rule.Id, rule.Kind, rule.Statistic, null, Array.Empty<string>(),
            rule.Value, armor);
    }

    private static RequirementDeclaration ParseRequirement(JsonElement raw)
    {
        if (raw.ValueKind != JsonValueKind.Object)
        {
            throw Invalid();
        }

        if (raw.TryGetProperty("subject", out var subject) && subject.ValueKind == JsonValueKind.String
            && subject.GetString() is "character-level" or "current-or-nearest")
        {
            var nearest = subject.GetString() == "current-or-nearest";
            if (nearest)
            {
                Fields(raw, "subject", "progression", "atLeast");
            }
            else
            {
                Fields(raw, "subject", "atLeast");
            }
            var minimum = Int32(raw, "atLeast");
            if (minimum is < 0 or > 20)
            {
                throw Invalid();
            }
            Starlights.RuleSets.Core.Progression.LevelSubject levelSubject = nearest
                ? new Starlights.RuleSets.Core.Progression.LevelSubject.CurrentOrNearest(Text(raw, "progression"))
                : new Starlights.RuleSets.Core.Progression.LevelSubject.CharacterLevel();
            return new MinimumLevelRequirement(new(levelSubject, minimum));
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
        if (raw.ValueKind != JsonValueKind.Object)
        {
            throw Invalid();
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        if (raw.EnumerateObject().Any(property =>
                property.Name is not ("kind" or "armorClass" or "dexterity") || !names.Add(property.Name))
            || !raw.TryGetProperty("armorClass", out var value)
            || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var armorClass)
            || armorClass is < 1 or > 30)
        {
            throw Invalid();
        }

        var addDexterity = raw.TryGetProperty("dexterity", out var dexterity);
        if (addDexterity && (dexterity.ValueKind != JsonValueKind.String || dexterity.GetString() != "full"))
        {
            throw Invalid();
        }

        return new ArmorProperty(armorClass, addDexterity);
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

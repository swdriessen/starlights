using System.Globalization;
using System.Text.Json;
using Starlights.RuleSets.Core.Content;

namespace Starlights.RuleSets.DND5E5.Content;

/// <summary>
/// Parses and validates the reference build's explicit, non-executable content subset.
/// </summary>
public sealed class ContentPack
{
    private static readonly IReadOnlyDictionary<string, Func<JsonElement, IElementProperty>> ElementDeclarationHandlers =
        RegisterHandlers(
            ("ability", ParseAbility));

    private static readonly IReadOnlyDictionary<string, Func<JsonElement, IElementProperty>> PropertyHandlers =
        RegisterHandlers(
            ("armor", ParseArmor),
            ("weapon", ParseWeapon),
            ("weapon-mastery", ParseWeaponMastery),
            ("standard-array", ParseStandardArray),
            ("starting-package", ParseStartingPackage));

    private static readonly IReadOnlyDictionary<string, Func<JsonElement, ContentRule>> RuleHandlers =
        RegisterHandlers(
            ("grant", ParseGrantRule),
            ("selection", ParseSelectionRule),
            ("statistic", ParseStatisticRule));

    private static readonly IReadOnlyDictionary<string, Func<JsonElement, SheetValue>> SheetValueHandlers =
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
        PackId = document.Id;
        Version = document.Version;
        var elementIndexBuilder = new ContentElementIndex<ContentElement>.Builder();
        foreach (var commonElement in document.Elements.Values)
        {
            var raw = commonElement.RawElement;
            var properties = new List<IElementProperty>();
            foreach (var declaration in ElementDeclarationHandlers)
            {
                if (raw.TryGetProperty(declaration.Key, out var value))
                {
                    properties.Add(declaration.Value(value));
                }
            }
            if (raw.TryGetProperty("properties", out var parts))
            {
                if (parts.ValueKind != JsonValueKind.Array)
                {
                    throw Invalid();
                }

                foreach (var part in parts.EnumerateArray())
                {
                    properties.Add(ParseProperty(part));
                }
            }

            if (properties.GroupBy(property => property.GetType()).Any(group => group.Count() > 1))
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
                            if (!SheetValueHandlers.TryGetValue(kind, out var handler))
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
            var element = new ContentElement(commonElement.Id, commonElement.Name, commonElement.Type,
                commonElement.Description, Array.AsReadOnly(rules), properties.AsReadOnly(), entries.AsReadOnly(),
                new System.Collections.ObjectModel.ReadOnlyDictionary<string, SheetValue>(values));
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

        foreach (var element in elements.Values)
        {
            foreach (var rule in element.Rules)
            {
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
                && (!elements.TryGetValue(mastery.WeaponId, out var weaponDefinition) || weaponDefinition.Property<WeaponProperty>() is null))
            {
                throw Invalid();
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
        Elements = elements;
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
    /// Gets validated definitions by stable identity.
    /// </summary>
    public IReadOnlyDictionary<string, ContentElement> Elements { get; }

    internal void ValidateCharacterRoot(string characterElementId)
    {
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
        if (!RuleHandlers.TryGetValue(kind, out var handler))
        {
            throw Invalid();
        }

        return handler(raw);
    }

    private static ContentRule ParseGrantRule(JsonElement raw)
    {
        Fields(raw, "id", "kind", "target", "options", "count", "operation", "value", "requirement");
        RejectNonStatisticRequirement(raw);
        return new(Text(raw, "id"), "grant", Text(raw, "target"), null, Array.Empty<string>(),
            Count(raw), null, false);
    }

    private static ContentRule ParseSelectionRule(JsonElement raw)
    {
        Fields(raw, "id", "kind", "target", "options", "count", "operation", "value", "requirement");
        RejectNonStatisticRequirement(raw);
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
            Count(raw), null, false);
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

    private static void RejectNonStatisticRequirement(JsonElement raw)
    {
        if (raw.TryGetProperty("requirement", out _))
        {
            throw Invalid();
        }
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
        if (!PropertyHandlers.TryGetValue(kind, out var handler))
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

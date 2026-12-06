using Starlights.RuleSets.DND5E5.Abilities;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building.Migration;

internal static class FighterMigrationPreflight
{
    internal static FighterMigrationDiagnostic? Check(FighterMigrationArtifacts artifacts, BuildFacts facts)
    {
        foreach (var pair in facts.Choices)
        {
            if (pair.Key == FighterMigrationArtifacts.Root + "/class/" + FighterMigrationArtifacts.Fighter + "/masteries")
            {
                continue; // Independently checked as typed class intent by the target context factory.
            }
            var rule = Selection(artifacts.Target, pair.Key);
            if (rule is null)
            {
                return Target("target.decision-unrepresentable", "/Facts/Choices/" + FighterMigrationPath.Token(pair.Key));
            }
            for (var index = 0; index < pair.Value.Count; index++)
            {
                if (!artifacts.Target.Elements.TryGetValue(pair.Value[index], out var element) || !ContentPack.Matches(rule, element))
                {
                    return Target("target.answer-unrepresentable", "/Facts/Choices/" + FighterMigrationPath.Token(pair.Key) + "/" + index);
                }
            }
        }
        var inputs = Inputs(artifacts.Source, facts);
        if (inputs is not null)
        {
            return inputs;
        }
        if (facts.SourceIds is { } sources)
        {
            for (var index = 0; index < sources.Count; index++)
            {
                if (sources[index] != FighterMigrationArtifacts.SourceId || sources.Take(index).Contains(sources[index], StringComparer.Ordinal))
                {
                    return Source("source.source-set-unclassified", "/Facts/SourceIds/" + index);
                }
            }
        }
        var selections = new HashSet<string>(StringComparer.Ordinal);
        var owned = new Dictionary<string, OwnedItem>(StringComparer.Ordinal);
        for (var receiptIndex = 0; receiptIndex < facts.Receipts.Count; receiptIndex++)
        {
            var receipt = facts.Receipts[receiptIndex];
            var path = "/Facts/Receipts/" + receiptIndex;
            var sourceRule = Selection(artifacts.Source, receipt.SelectionId);
            if (!selections.Add(receipt.SelectionId))
            {
                return Invalid(path + "/SelectionId");
            }
            if (sourceRule is null || !artifacts.Source.Elements.TryGetValue(receipt.OptionId, out var option)
                || option.Property<PackageProperty>() is null || !ContentPack.Matches(sourceRule, option))
            {
                return Source("source.receipt-origin-unclassified", path + "/OptionId");
            }
            var targetRule = Selection(artifacts.Target, receipt.SelectionId);
            if (targetRule is null || !artifacts.Target.Elements.TryGetValue(receipt.OptionId, out var targetOption)
                || targetOption.Property<PackageProperty>() is not { } targetPackage || !ContentPack.Matches(targetRule, targetOption))
            {
                return Target("target.receipt-option-unresolved", path + "/OptionId");
            }
            // A receipt is independent of the current answer. Validate a named package
            // decision against its declaration/domain, never reclaim it from today's choices.
            foreach (var item in targetPackage.Items.Where(item => item.TargetSelection is not null))
            {
                if (Selection(artifacts.Target, item.TargetSelection!) is null)
                {
                    return Target("target.receipt-option-unresolved", path + "/OptionId");
                }
            }
            for (var itemIndex = 0; itemIndex < receipt.Items.Count; itemIndex++)
            {
                var item = receipt.Items[itemIndex];
                var itemPath = path + "/Items/" + itemIndex;
                if (!owned.TryAdd(item.Id, item))
                {
                    return Invalid(itemPath + "/Id");
                }
                if (!artifacts.Source.Elements.ContainsKey(item.ElementId))
                {
                    return Source("source.owned-element-unclassified", itemPath + "/ElementId");
                }
                if (!artifacts.Target.Elements.ContainsKey(item.ElementId))
                {
                    return Target("target.owned-element-unresolved", itemPath + "/ElementId");
                }
                // Resolve each concrete source package item through the target package's
                // actual declaration, including the Dice -> named gaming-set Selection.
                // This neither compares quantities/prices nor consults today's answers.
                if (option.Property<PackageProperty>()!.Items.Any(packageItem => packageItem.Target == item.ElementId
                        || packageItem.TargetSelection is { } sourceDecision && Selection(artifacts.Source, sourceDecision) is { } sourceDomain
                            && ContentPack.Matches(sourceDomain, artifacts.Source.Elements[item.ElementId]))
                    && !targetPackage.Items.Any(packageItem => packageItem.Target == item.ElementId
                        || packageItem.TargetSelection is { } decision
                            && Selection(artifacts.Target, decision) is { } domain
                            && ContentPack.Matches(domain, artifacts.Target.Elements[item.ElementId])))
                {
                    return Target("target.owned-element-unresolved", itemPath + "/ElementId");
                }
            }
        }
        foreach (var (id, field, armor) in new[] { (facts.ArmorId, "ArmorId", true), (facts.WeaponId, "WeaponId", false) })
        {
            if (id is null)
            {
                continue;
            }
            if (!owned.TryGetValue(id, out var item)
                || (armor ? artifacts.Source.Elements[item.ElementId].Property<ArmorProperty>() is null
                    : !Weapon(artifacts.Source.Elements[item.ElementId])))
            {
                return Invalid("/Facts/" + field);
            }
            if (armor ? artifacts.Target.Elements[item.ElementId].Property<ArmorProperty>() is null
                : !Weapon(artifacts.Target.Elements[item.ElementId]))
            {
                return Target(armor ? "target.armor-reference-unresolved" : "target.weapon-reference-unresolved", "/Facts/" + field);
            }
        }
        return null;
    }

    private static FighterMigrationDiagnostic? Inputs(ContentPack pack, BuildFacts facts)
    {
        var prefixes = pack.Elements.Values.Where(element => element.Property<AbilityProperty>() is not null)
            .Select(element => element.Property<AbilityProperty>()!.Prefix).ToHashSet(StringComparer.Ordinal);
        var available = facts.AbilityGeneration.Method == "application-rolls"
            ? facts.AbilityGeneration.Rolls.Select(roll => roll.Total).ToArray()
            : pack.Elements[FighterMigrationArtifacts.Root].Property<StandardArrayProperty>()!.Values;
        var used = new Dictionary<int, int>();
        foreach (var pair in facts.Inputs)
        {
            var path = "/Facts/Inputs/" + FighterMigrationPath.Token(pair.Key);
            if (!prefixes.Contains(pair.Key))
            {
                return Source("source.input-undeclared", path);
            }
            if (facts.AbilityGeneration.Method == "point-buy" && pair.Value is < 8 or > 15
                || facts.AbilityGeneration.Method == "physical-dice" && pair.Value is < 3 or > 18)
            {
                return Invalid(path);
            }
            if (facts.AbilityGeneration.Method is "standard-array" or "application-rolls")
            {
                used[pair.Value] = used.GetValueOrDefault(pair.Value) + 1;
                if (used[pair.Value] > available.Count(value => value == pair.Value))
                {
                    return Invalid(path);
                }
            }
        }
        return facts.AbilityGeneration.Method == "point-buy" && facts.Inputs.Values.Sum(AbilityGeneration.PointCost) > 27
            ? Invalid("/Facts/Inputs") : null;
    }

    private static ContentRule? Selection(ContentPack pack, string identity)
    {
        var prefix = FighterMigrationArtifacts.Root + "/";
        if (!identity.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }
        var parts = identity[prefix.Length..].Split('/');
        var root = pack.Elements[FighterMigrationArtifacts.Root];
        if (parts.Length == 1)
        {
            return root.Rules.SingleOrDefault(rule => rule.Kind == "selection" && rule.Id == parts[0]);
        }
        var parent = root.Rules.SingleOrDefault(rule => rule.Kind == "selection" && rule.Id == parts[0]);
        return parts.Length == 3 && parent is not null && pack.Elements.TryGetValue(parts[1], out var element)
            && ContentPack.Matches(parent, element)
            ? element.Rules.SingleOrDefault(rule => rule.Kind == "selection" && rule.Id == parts[2]) : null;
    }

    private static bool Weapon(ContentElement element)
    {
        return element.Property<WeaponProperty>() is not null || element.Property<WeaponProfileProperty>() is not null;
    }

    private static FighterMigrationDiagnostic Source(string reason, string pointer)
    {
        return new("source-classification-unresolved", reason, "Source.Composition#" + pointer);
    }

    private static FighterMigrationDiagnostic Invalid(string pointer)
    {
        return new("source-validation-invalid", "source.contract-invalid", "Source.Composition#" + pointer);
    }

    private static FighterMigrationDiagnostic Target(string reason, string pointer)
    {
        return new("target-representation-unresolved", reason, "Target.Composition#" + pointer);
    }
}

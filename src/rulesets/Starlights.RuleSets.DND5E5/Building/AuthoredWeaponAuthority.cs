using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

// Reads only qualified occurrences, current owned receipts and explicit hand intent.
internal static class AuthoredWeaponAuthority
{
    internal static AuthoredWeaponView Project(ContentPack pack, BuildFacts facts, BuildView view)
    {
        var bodies = view.Occurrences.Select(item => item.Element.Property<HandPositionsProperty>())
            .Where(item => item is not null).ToArray();
        var hands = bodies is [var body] ? body!.Positions.Select(item => item.Id).ToArray() : [];
        var issues = hands.Length == 2 ? Array.Empty<EligibilityReason>()
            : [Reason("weapon.body-unresolved", "The wielding positions are unavailable.", "body", "wield")];
        var owned = facts.Receipts.SelectMany(receipt => receipt.Items).ToArray();
        var allocations = facts.WeaponAllocations
            ?? throw new InvalidSavedBuildCompositionException("The weapon allocation facts are missing.");
        var selectedSources = view.Sources.Where(source => source.Selected).Select(source => source.Id)
            .ToHashSet(StringComparer.Ordinal);

        (OwnedItem? Item, ContentElement? Element, WeaponProfileProperty? Profile) Find(string id)
        {
            var matches = owned.Where(item => item.Id == id && item.Quantity > 0).Take(2).ToArray();
            if (matches is not [var item] || !pack.Elements.TryGetValue(item.ElementId, out var element)
                || element.SourceId is not null && !selectedSources.Contains(element.SourceId)
                || element.Property<ItemRoleProperty>()?.Role != "weapon"
                || element.Property<WeaponProfileProperty>() is not { } profile)
            {
                return (null, null, null);
            }
            return (item, element, profile);
        }

        EligibilityReason[] Invalid(WeaponAllocationFacts.Entry entry)
        {
            var (_, _, profile) = Find(entry.OwnedItemId);
            var use = profile?.Uses.SingleOrDefault(item => item.Id == entry.UseId);
            return hands.Length == 2 && use is not null && use.Hands == entry.HandIds.Count
                && entry.HandIds.All(id => hands.Contains(id, StringComparer.Ordinal))
                ? []
                : [Reason("weapon.allocation-unavailable", "The retained item, use or hand allocation is unavailable.",
                    "item", entry.OwnedItemId)];
        }

        var active = allocations.Entries.Select(entry =>
        {
            var reasons = Invalid(entry);
            return new AuthoredWeaponAllocation(entry.OwnedItemId, entry.UseId, entry.HandIds,
                reasons.Length == 0, reasons);
        }).ToArray();
        var offers = owned.Select(item => item.Id).Distinct(StringComparer.Ordinal).Select(id =>
        {
            var (_, _, profile) = Find(id);
            var available = profile is not null && hands.Length == 2;
            var uses = available ? profile!.Uses.Select(use => new AuthoredWeaponUse(use.Id, use.Label,
                use.Hands == 1
                    ? Array.AsReadOnly(hands.Select(hand => (IReadOnlyList<string>)Array.AsReadOnly(new[] { hand })).ToArray())
                    : Array.AsReadOnly(new IReadOnlyList<string>[] { Array.AsReadOnly(hands.ToArray()) }))).ToArray()
                : [];
            return new AuthoredWeaponOffer(id, available ? "available" : "unavailable",
                available ? [] : [Reason("weapon.offer-unavailable", "This owned item cannot be wielded.",
                    "item", id)], uses);
        }).ToArray();
        var abilityValues = view.Abilities.ToDictionary(item => item.Id,
            item => item.IsFallback ? null : item.Modifier, StringComparer.Ordinal);
        var proficiency = view.Statistics.SingleOrDefault(item => item.Id == "proficiency-bonus")?.Value;
        var feats = view.Occurrences.Select(occurrence =>
                (occurrence.Path, Definition: occurrence.Element.Property<FeatDefinitionProperty>()))
            .Where(item => item.Definition is not null).ToArray();
        var pairedLight = active.Length == 2 && active.All(item => item.Valid
            && Find(item.OwnedItemId).Profile is { } profile
            && profile.Classification == "melee" && profile.Traits.Contains("light", StringComparer.Ordinal)
            && profile.Uses.Single(use => use.Id == item.UseId) is { Mode: "melee", Hands: 1 });
        var attacks = active.Select(entry =>
        {
            var (item, element, profile) = Find(entry.OwnedItemId);
            var use = profile?.Uses.SingleOrDefault(candidate => candidate.Id == entry.UseId);
            var errors = entry.Reasons.ToList();
            var training = profile is null ? [] : view.Occurrences
                .Where(occurrence => occurrence.Element.Property<WeaponProficiencyProperty>() is { } property
                    && property.Categories.Contains(profile.TrainingCategory, StringComparer.Ordinal))
                .Select(occurrence => occurrence.Path).ToArray();
            if (profile is not null && (training.Length == 0 || proficiency is null))
            {
                errors.Add(Reason("weapon.proficiency-unresolved", "Weapon proficiency is unresolved.",
                    "item", entry.OwnedItemId));
            }
            if (use is not null && use.Abilities.Any(ability => !abilityValues.TryGetValue(ability, out var value) || value is null))
            {
                errors.Add(Reason("weapon.ability-unresolved", "The attack ability is unresolved.",
                    "item", entry.OwnedItemId));
            }
            if (use?.AmmunitionItemId is { } ammunition
                && (!pack.Elements.TryGetValue(ammunition, out var ammoElement)
                    || ammoElement.Property<AmmunitionProperty>() is null
                    || !owned.Any(candidate => candidate.ElementId == ammunition && candidate.Quantity > 0)
                    || ammoElement.SourceId is not null && !selectedSources.Contains(ammoElement.SourceId)))
            {
                errors.Add(Reason("weapon.ammunition-unavailable", "The required ammunition is unavailable.",
                    "item", entry.OwnedItemId));
            }
            var alternatives = new List<AuthoredWeaponAlternative>();
            if (errors.Count == 0)
            {
                foreach (var (path, feat) in feats)
                {
                    if (use is { Mode: "melee", Hands: 2 }
                        && profile!.Traits.Contains("two-handed", StringComparer.Ordinal)
                        && feat!.Effects.OfType<FeatDefinitionProperty.MeleeTwoHandDamageDieMinimum>().Any())
                    {
                        alternatives.Add(new("damage-die-minimum", path, "Two-handed melee use",
                            "Treat each qualifying damage die roll of 1 or 2 as 3."));
                    }
                    if (pairedLight && feat!.Effects.OfType<FeatDefinitionProperty.LightWeaponExtraDamageAbilityModifier>().Any())
                    {
                        alternatives.Add(new("light-extra-attack", path, "Eligible Light-weapon extra attack",
                            "Add the ability modifier to eligible extra-attack damage if normally omitted."));
                    }
                }
            }
            if (errors.Count != 0 || item is null || element is null || profile is null || use is null)
            {
                return new AuthoredWeaponAttack(entry.OwnedItemId, entry.UseId, element?.Name ?? entry.OwnedItemId,
                    "unresolved", null, null, errors, alternatives);
            }
            var modifier = use.Abilities.Select(ability => abilityValues[ability]!.Value).Max();
            var rangedBonus = profile.Classification == "ranged"
                ? feats.SelectMany(feat => feat.Definition!.Effects.OfType<FeatDefinitionProperty.RangedWeaponAttackBonus>())
                    .Sum(effect => effect.Value)
                : 0;
            var damage = $"{use.Damage}{(modifier < 0 ? "" : "+")}{modifier} {use.DamageType}";
            return new AuthoredWeaponAttack(entry.OwnedItemId, entry.UseId, element.Name, "resolved",
                checked(modifier + proficiency!.Value + rangedBonus), damage, [], alternatives);
        }).ToArray();
        return new(offers, active, attacks, issues);
    }

    private static EligibilityReason Reason(string code, string message, string kind, string id)
    {
        return new(code, message, new DiagnosticSubject(kind, id, null), []);
    }
}

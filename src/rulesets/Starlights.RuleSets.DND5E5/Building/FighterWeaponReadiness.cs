using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

// Read-only target readiness, independent of creation/migration origin.
internal static class FighterWeaponReadiness
{
    internal static IReadOnlyList<EligibilityReason> Project(
        BuildRules rules, ICharacterComposition composition, BuildView evaluatedView)
    {
        var facts = BuildRules.Facts(composition);
        if (facts.WeaponId is null)
        {
            return [];
        }

        var subject = new DiagnosticSubject("owned-item", facts.WeaponId, null);
        var matches = facts.Receipts.SelectMany(receipt => receipt.Items)
            .Where(item => item.Id == facts.WeaponId).ToArray();
        // Source exclusion changes usability, not declared ownership/reference validity.
        // Do not require the weapon's Source to be currently selected.
        if (matches.Length != 1 || matches[0].Quantity < 1
            || rules.Element(matches[0].ElementId).Property<WeaponProfileProperty>() is null)
        {
            return [new("weapon.reference-unresolved",
                "The allocated weapon reference does not identify one supported owned weapon.", subject, [])];
        }

        // The supplied view overload avoids View -> offers -> View recursion.
        var offer = FighterWieldOffers.Project(rules, composition, evaluatedView)
            .SingleOrDefault(value => value.OwnedItemId == facts.WeaponId);
        var intents = facts.WieldIntents!.Where(value => value.OwnedItemId == facts.WeaponId).ToArray();
        var valid = intents.Length == 1 && offer is { State: "available", Choices: not null }
            && offer.Choices.Any(choice => choice.HandIds.Count > 0
                && choice.HandIds.Count == intents[0].HandIds.Count
                && choice.HandIds.ToHashSet(StringComparer.Ordinal).SetEquals(intents[0].HandIds));
        if (valid)
        {
            return [];
        }

        var issues = new List<EligibilityReason>
        {
            new("weapon.wield-intent-required",
                "The allocated weapon is not assigned to a valid hand set and is not attack-ready. Choose its permitted hand assignment explicitly.",
                subject, [])
        };
        if (offer is not { State: "available" })
        {
            issues.Add(new("wield.context-unavailable",
                "The current body or permitted hand context for the retained weapon is unavailable.", subject, []));
        }
        return Array.AsReadOnly(issues.ToArray());
    }
}

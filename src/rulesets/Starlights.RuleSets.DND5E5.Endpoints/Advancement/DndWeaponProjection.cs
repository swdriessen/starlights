using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Endpoints.Advancement;

// All inputs are the authorized snapshot and its existing Ruleset view.
internal static class DndWeaponProjection
{
    internal sealed record Result(IReadOnlyList<DndWieldOffer> Offers,
        IReadOnlyList<DndHandIntent> Intents, IReadOnlyList<DndWeaponAttack> Attacks);

    internal static Result Project(BuildRules rules, ICharacterComposition composition, BuildView view)
    {
        var facts = BuildRules.Facts(composition);
        var rawOffers = FighterWieldOffers.Project(rules, composition, view);
        var offers = rawOffers.Select(offer => new DndWieldOffer(offer.OwnedItemId, offer.ElementId,
            offer.State switch
            {
                "available" => DndWieldOfferState.Available,
                "unavailable" => DndWieldOfferState.Unavailable,
                _ => DndWieldOfferState.Unresolved
            }, offer.Reasons.Select(message => Reason("wield.context-unavailable", message, offer.OwnedItemId)).ToArray(),
            offer.Choices?.Select(choice => new DndWieldChoice(choice.HandIds,
                choice.Hands.Select(hand => new DndWieldHand(hand.Id, hand.Label)).ToArray(),
                choice.Uses.Select(use => new DndWieldUse(use.Id, use.Label, Mode(use.Mode))).ToArray())).ToArray(),
            offer.AutomaticHandIds)).ToArray();
        var intents = facts.WieldIntents!.Select(intent =>
        {
            var offer = rawOffers.SingleOrDefault(value => value.OwnedItemId == intent.OwnedItemId);
            var active = facts.WeaponId == intent.OwnedItemId;
            var state = !active ? DndHandState.Inactive
                : offer is null ? DndHandState.Invalid
                : offer.State == "unresolved" ? DndHandState.Unresolved
                : offer.Choices?.Any(choice => choice.HandIds.Count == intent.HandIds.Count
                    && choice.HandIds.ToHashSet(StringComparer.Ordinal).SetEquals(intent.HandIds)) == true
                    ? DndHandState.Active : DndHandState.Invalid;
            var reasons = state == DndHandState.Active ? [] : new[]
            {
                Reason(state == DndHandState.Inactive ? "wield.inactive" : "wield.intent-unavailable",
                    state == DndHandState.Inactive ? "The retained allocation is not the current weapon."
                        : "The retained hand allocation cannot currently be applied.", intent.OwnedItemId)
            };
            return new DndHandIntent(intent.OwnedItemId, intent.HandIds, state, reasons);
        }).ToArray();

        var selected = facts.Receipts.SelectMany(receipt => receipt.Items)
            .SingleOrDefault(item => item.Id == facts.WeaponId && item.Quantity > 0);
        if (selected is null || rules.Element(selected.ElementId).Property<WeaponProfileProperty>() is not { } profile)
        {
            return new(offers, intents, []);
        }

        var hand = intents.SingleOrDefault(item => item.OwnedItemId == selected.Id);
        var handVerified = hand?.State == DndHandState.Active;
        var uses = handVerified ? profile.Uses.Where(use => use.Hands == hand!.HandIds.Count) : profile.Uses;
        var abilities = view.Abilities.ToDictionary(ability => ability.Id,
            ability => ability is { IsFallback: false, Issue: null, CalculationIssues.Count: 0 }
                ? ability.Modifier : null, StringComparer.Ordinal);
        var proficiency = view.Statistics.SingleOrDefault(value => value.Id == "weapon-proficiency");
        var proficiencyValue = proficiency is { Value: not null, CalculationIssues.Count: 0, Sources.Count: > 0 }
            ? proficiency.Value : null;
        var source = proficiencyValue is null ? null : proficiency!.Sources[0];
        var archery = view.Occurrences.Where(item => item.Element.Id == "srd521:fighting-style:archery")
            .Select(item => item.Path).ToList();
        foreach (var selection in view.Selections)
        {
            if (!FighterChoiceIdentity.TryReadSelection(selection.Id, out var origin) || origin is null)
            {
                continue;
            }

            if (selection.AnswerStatuses.Any(answer => answer.AnswerId == "srd521:fighting-style:archery"
                    && answer.State == AnswerState.Active))
            {
                archery.Add(FighterChoiceIdentity.Answer(origin.EntryId, origin.GrantPath, origin.DecisionId,
                    "srd521:fighting-style:archery"));
            }
        }
        var heavyAbility = profile.Classification == "melee" ? "strength" : "dexterity";
        var heavySatisfied = !profile.Traits.Contains("heavy", StringComparer.Ordinal)
            || view.Abilities.SingleOrDefault(value => value.Id == heavyAbility)
                is { IsFallback: false, Issue: null, CalculationIssues.Count: 0, Score: >= 13 };
        // The current attack contract has no disadvantage representation. Heavy weapons
        // therefore resolve only when the independently known threshold avoids it.
        var dependenciesKnown = heavySatisfied && !rules.HasUnverifiedClassChoices(composition, view)
            && !view.ReadinessIssues.Any(reason => reason.Code == "feat.dependencies-unavailable");
        var attacks = uses.Select(use =>
        {
            bool? ammunition = use.AmmunitionItemId is null ? null : facts.Receipts.SelectMany(receipt => receipt.Items)
                .Any(item => item.ElementId == use.AmmunitionItemId && item.Quantity > 0);
            var calculation = FighterWeaponAttackCalculator.Calculate(selected.Id, profile, use, abilities,
                dependenciesKnown ? proficiencyValue : null, dependenciesKnown ? source : null,
                archery, handVerified, ammunition);
            var issues = calculation.Issues.Select(message => Reason("attack.unresolved", message, selected.Id)).ToArray();
            return new DndWeaponAttack(selected.Id, selected.ElementId, use.Id, rules.Element(selected.ElementId).Name,
                Mode(use.Mode), use.Delivery switch
                {
                    "melee" => DndAttackDelivery.Melee,
                    "thrown" => DndAttackDelivery.Thrown,
                    _ => DndAttackDelivery.Ammunition
                }, use.ReachFeet, use.RangeFeet?.Normal, use.RangeFeet?.Long,
                issues.Length == 0 ? DndPartialResults.ResultState.Resolved : DndPartialResults.ResultState.Unresolved,
                calculation.ToHit, calculation.Damage, calculation.Contributions.Select(value =>
                    new DndAttackContribution(value.Kind switch
                    {
                        "item-use" => DndAttackContributionKind.ItemUse,
                        "ability" => DndAttackContributionKind.Ability,
                        "proficiency" => DndAttackContributionKind.Proficiency,
                        _ => DndAttackContributionKind.Feat
                    }, value.Source, value.Value)).ToArray(), issues,
                DndWeaponMasteryProjection.Project(rules, facts, view, selected.ElementId, profile));
        }).ToArray();
        return new(offers, intents, attacks);
    }

    private static DndAttackMode Mode(string mode)
    {
        return mode == "melee" ? DndAttackMode.Melee : DndAttackMode.Ranged;
    }

    private static CharacterReasonResponse Reason(string code, string message, string id)
    {
        return new(code, message, new("owned-item", id, null), []);
    }
}

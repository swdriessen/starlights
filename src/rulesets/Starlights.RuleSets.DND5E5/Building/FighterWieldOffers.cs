using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Projects bounded, server-authored hand alternatives for the frozen weapon successor.</summary>
internal static class FighterWieldOffers
{
    internal sealed record Hand(string Id, string Label);
    internal sealed record Use(string Id, string Label, string Mode);
    internal sealed record Choice(IReadOnlyList<string> HandIds, IReadOnlyList<Hand> Hands, IReadOnlyList<Use> Uses);
    internal sealed record Offer(string OwnedItemId, string ElementId, string State,
        IReadOnlyList<string> Reasons, IReadOnlyList<Choice>? Choices, IReadOnlyList<string>? AutomaticHandIds);

    internal static IReadOnlyList<Offer> Project(BuildRules rules, ICharacterComposition composition)
    {
        return Project(rules, composition, rules.View(composition));
    }

    internal static IReadOnlyList<Offer> Project(BuildRules rules, ICharacterComposition composition, BuildView view)
    {
        if (rules.Content.PackId != "srd-5.2.1-f05" || rules.Content.PackVersion is not ("1.2.0" or "1.3.0")
            || rules.Content.CharacterElementId != "srd521:character:default")
        {
            throw new InvalidOperationException("Wield offers require the exact weapon successor.");
        }

        rules.Validate(composition);
        var facts = BuildRules.Facts(composition);
        var bodies = view.Occurrences.Where(occurrence =>
            occurrence.Element.Property<HandPositionsProperty>() is not null).ToArray();
        // This frozen binding has exactly the single weapon role and worn armor; no other
        // hand-bearing allocation is modeled. Do not extend this proof to other pins.
        var completeBody = bodies.Length == 1
            && bodies[0].Element.Id == "srd521:species:human"
            && bodies[0].Element.Property<HandPositionsProperty>() is { Positions.Count: 2 };
        var positions = completeBody
            ? bodies[0].Element.Property<HandPositionsProperty>()!.Positions
            : null;
        var results = new List<Offer>();
        foreach (var item in facts.Receipts.SelectMany(receipt => receipt.Items))
        {
            var profile = rules.Element(item.ElementId).Property<WeaponProfileProperty>();
            if (item.Quantity < 1 || profile is null)
            {
                continue;
            }

            if (positions is null)
            {
                results.Add(new(item.Id, item.ElementId, "unresolved",
                    ["The current supported body and hand context is not established."], null, null));
                continue;
            }

            var combinations = positions.Select(position => new[] { position })
                .Concat([positions.ToArray()]).ToArray();
            var choices = combinations.Select(hands =>
            {
                var uses = profile.Uses.Where(use => use.Hands == hands.Length)
                    .Select(use => new Use(use.Id, use.Label, use.Mode)).ToArray();
                return new Choice(hands.Select(hand => hand.Id).ToArray(),
                    hands.Select(hand => new Hand(hand.Id, hand.Label)).ToArray(), uses);
            }).Where(choice => choice.Uses.Count > 0).ToArray();
            results.Add(choices.Length == 0
                ? new(item.Id, item.ElementId, "unavailable", ["No permitted hand set matches this weapon."], [], null)
                : new(item.Id, item.ElementId, "available", [], choices,
                    choices.Length == 1 ? choices[0].HandIds : null));
        }

        return Array.AsReadOnly(results.ToArray());
    }
}

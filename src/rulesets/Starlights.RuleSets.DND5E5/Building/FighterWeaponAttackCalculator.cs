using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Calculates one already-qualified, explicitly allocated pinned weapon use.</summary>
internal static class FighterWeaponAttackCalculator
{
    internal sealed record Contribution(string Kind, string Source, int? Value);
    internal sealed record Result(int? ToHit, string? Damage, IReadOnlyList<Contribution> Contributions,
        IReadOnlyList<string> Issues);

    internal static Result Calculate(string ownedItemId, WeaponProfileProperty profile, WeaponProfileProperty.Use use,
        IReadOnlyDictionary<string, int?> abilityModifiers, int? proficiency, string? proficiencySource,
        IReadOnlyList<string> archerySources, bool handAllocationVerified, bool? ammunitionAvailable)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ownedItemId);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(use);
        if (!profile.Uses.Contains(use))
        {
            throw new ArgumentException("The use must belong to the pinned weapon profile.", nameof(use));
        }

        var issues = new List<string>();
        if (!handAllocationVerified)
        {
            issues.Add("The required hand allocation is unresolved.");
        }

        if (use.AmmunitionItemId is not null && ammunitionAvailable != true)
        {
            issues.Add("The required ammunition is unavailable or unresolved.");
        }

        if (proficiency is null || string.IsNullOrWhiteSpace(proficiencySource))
        {
            issues.Add("Weapon proficiency is unresolved.");
        }

        if (use.Abilities.Any(ability => !abilityModifiers.TryGetValue(ability, out var value) || value is null))
        {
            issues.Add("The required attack ability is unresolved.");
        }

        if (archerySources.Any(string.IsNullOrWhiteSpace)
            || archerySources.Distinct(StringComparer.Ordinal).Count() != archerySources.Count)
        {
            throw new ArgumentException("Archery occurrences must be unique and identified.", nameof(archerySources));
        }

        if (issues.Count > 0)
        {
            return new(null, null, [], Array.AsReadOnly(issues.ToArray()));
        }

        var ability = use.Abilities.OrderByDescending(id => abilityModifiers[id])
            .ThenBy(id => id, StringComparer.Ordinal).First();
        var modifier = abilityModifiers[ability]!.Value;
        var archery = profile.Classification == "ranged" ? archerySources : [];
        var contributions = new List<Contribution>
        {
            new("item-use", $"{ownedItemId}/{use.Id}", null),
            new("ability", ability, modifier),
            new("proficiency", proficiencySource!, proficiency)
        };
        contributions.AddRange(archery.Select(source => new Contribution("feat", source, 2)));
        return new(checked(modifier + proficiency!.Value + 2 * archery.Count),
            $"{use.Damage}{(modifier < 0 ? "" : "+")}{modifier} {use.DamageType}",
            Array.AsReadOnly(contributions.ToArray()), []);
    }
}

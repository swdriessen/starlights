using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Progression;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

// The capability owns exactly one direct HP Grant. Inspect declarations, not
// just the currently applied occurrences, so later conditional activation
// cannot turn an advertised class into an unsupported partial application.
internal static class AuthoredHitPointGrantShape
{
    internal static (EligibilityResult Eligibility, ContentRule? Grant) Evaluate(
        ContentPack pack, ContentElement classElement)
    {
        var progression = classElement.GetComponent<ProgressionComponent>()?.Declaration;
        if (classElement.Type != "class" || progression is null
            || progression.Key != "class-level" || progression.Minimum != 1
            || progression.Maximum is < 1 or > 20)
        {
            return (new(EligibilityState.Unmet,
                [new("class.progression-unsupported",
                    "This class requires a supported class-level progression from level 1 through at most 20.",
                    new("element", classElement.Id, null), [])]), null);
        }

        var direct = classElement.Rules.Where(rule => rule.Kind == "grant"
            && pack.Elements[rule.Target!].Property<HitPointGainComponent>() is not null).ToArray();
        var self = direct.Where(rule => rule.Target == classElement.Id).ToArray();
        var indirect = new List<(ContentElement Owner, ContentRule Rule)>();
        // For each HP target H, search for its granting edge without visiting H.
        // Any reachable predecessor then has a simple path that does not contain H:
        // H->...->H alone is recursion, whereas C->...->X->H is a distinct grant.
        // This is O(H * (V + E)), not enumeration of exponentially many paths.
        var reachable = new HashSet<string>(StringComparer.Ordinal) { classElement.Id };
        var pending = new Queue<ContentElement>();
        pending.Enqueue(classElement);
        while (pending.TryDequeue(out var owner))
        {
            foreach (var rule in owner.Rules.Where(item => item.Kind == "grant"))
            {
                var target = pack.Elements[rule.Target!];
                if (reachable.Add(target.Id))
                {
                    pending.Enqueue(target);
                }
            }
        }
        foreach (var hpId in reachable.Where(id => pack.Elements[id].Property<HitPointGainComponent>() is not null))
        {
            var visited = new HashSet<string>(StringComparer.Ordinal) { classElement.Id };
            pending.Enqueue(classElement);
            while (pending.TryDequeue(out var owner))
            {
                foreach (var rule in owner.Rules.Where(item => item.Kind == "grant"))
                {
                    if (rule.Target == hpId)
                    {
                        if (owner.Id != classElement.Id)
                        {
                            indirect.Add((owner, rule));
                        }
                    }
                    else if (visited.Add(rule.Target!))
                    {
                        pending.Enqueue(pack.Elements[rule.Target!]);
                    }
                }
            }
        }

        if (direct.Length == 1 && self.Length == 0 && indirect.Count == 0
            && IsCompatible(progression, pack.Elements[direct[0].Target!].Property<HitPointGainComponent>()!))
        {
            return (EligibilityResult.Eligible, direct[0]);
        }

        var dependencies = direct.Select(rule => new DiagnosticSubject("rule", rule.Id, classElement.Id))
            .Concat(indirect.Select(item => new DiagnosticSubject("rule", item.Rule.Id, item.Owner.Id)))
            .ToArray();
        var message = self.Length > 0
            ? "This class's hit-point Grant is recursive and cannot create an independent occurrence."
            : indirect.Count > 0
            ? "This class has an indirect hit-point Grant, which this capability does not support."
            : direct.Length > 1
                ? "This class has multiple direct hit-point Grants, which this capability does not support."
                : direct.Length == 0
                    ? "This class requires exactly one direct hit-point Grant for this capability."
                    : "This class's hit-point Grant is incompatible with its supported progression or mechanic.";
        return (new(EligibilityState.Unmet,
            [new("class.hit-point-grant-unsupported", message,
                new("element", classElement.Id, null), Array.AsReadOnly(dependencies))]), null);
    }

    internal static bool IsCompatible(ProgressionDeclaration progression, HitPointGainComponent mechanic)
    {
        return progression.Key == "class-level" && progression.Minimum == 1
            && progression.Maximum is >= 1 and <= 20
            && mechanic.Mechanic == HitPointGainMechanic.SupportedKey
            && mechanic.ScopeKind == "per-attained-level" && mechanic.Subject == "current-or-nearest"
            && mechanic.Progression == progression.Key && mechanic.Target == "hit-points"
            && mechanic.Starting == "maximum-die" && mechanic.Die > 0
            && mechanic.Fixed > 0 && mechanic.Fixed <= mechanic.Die
            && mechanic.Modifier is "strength.modifier" or "dexterity.modifier"
                or "constitution.modifier" or "intelligence.modifier" or "wisdom.modifier" or "charisma.modifier";
    }
}

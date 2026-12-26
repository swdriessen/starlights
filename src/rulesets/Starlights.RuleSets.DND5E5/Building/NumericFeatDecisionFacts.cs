using System.Text.Json.Serialization;

namespace Starlights.RuleSets.DND5E5.Building;

// Structural facts are not proof that an owner exists or is authorized by content.
[JsonConverter(typeof(NumericFeatDecisionFactsJsonConverter))]
internal sealed class NumericFeatDecisionFacts
{
    internal NumericFeatDecisionFacts(IReadOnlyList<Decision> decisions)
    {
        ArgumentNullException.ThrowIfNull(decisions);
        if (decisions.Count > 1024
            || decisions.Any(decision => decision is null
                || decision.Owner is null
                || string.IsNullOrWhiteSpace(decision.Owner.RootElementId)
                || decision.Owner.Edges is null
                || decision.Owner.Edges.Count > 30
                || decision.Owner.Edges.Any(edge => edge is null || !ValidEdge(edge))
                || string.IsNullOrWhiteSpace(decision.DecisionId)
                || decision.Increases is null
                || decision.Increases.Count is < 1 or > 2
                || decision.Increases.Any(increase => increase is null
                    || string.IsNullOrWhiteSpace(increase.AbilityId)
                    || increase.Amount is < 1 or > 2)
                || decision.Increases.Select(increase => increase.AbilityId)
                    .Distinct(StringComparer.Ordinal).Count() != decision.Increases.Count))
        {
            throw new ArgumentException("Numeric feat decisions are structurally invalid.", nameof(decisions));
        }

        for (var i = 0; i < decisions.Count; i++)
        {
            for (var j = 0; j < i; j++)
            {
                if (SameKey(decisions[i], decisions[j]))
                {
                    throw new ArgumentException("Numeric feat decision owners must be unique.", nameof(decisions));
                }
            }
        }

        Decisions = Array.AsReadOnly(decisions.Select(decision => new Decision(
            new Owner(decision.Owner.RootElementId, Array.AsReadOnly(decision.Owner.Edges.ToArray())),
            decision.DecisionId, Array.AsReadOnly(decision.Increases.ToArray()))).ToArray());
    }

    internal IReadOnlyList<Decision> Decisions { get; }

    internal sealed record Owner(string RootElementId, IReadOnlyList<Edge> Edges);

    // Entry is a persisted advancement identity, not a content edge.
    internal sealed record Edge(string Kind, string? RuleId, string? ElementId, Guid? EntryId);

    internal sealed record Increase(string AbilityId, int Amount);

    internal sealed record Decision(Owner Owner, string DecisionId, IReadOnlyList<Increase> Increases);

    internal static bool SameKey(Decision left, Decision right)
    {
        return left.DecisionId == right.DecisionId
            && SameOwner(left.Owner, right.Owner);
    }

    internal static bool SameOwner(Owner left, Owner right)
    {
        return left.RootElementId == right.RootElementId && left.Edges.SequenceEqual(right.Edges);
    }

    private static bool ValidEdge(Edge edge)
    {
        return edge.Kind switch
        {
            "entry" => edge.EntryId is { } id && id != Guid.Empty
                && edge.RuleId is null && edge.ElementId is null,
            "grant" or "option" or "answer" => edge.EntryId is null
                && !string.IsNullOrWhiteSpace(edge.RuleId) && !string.IsNullOrWhiteSpace(edge.ElementId),
            _ => false
        };
    }
}

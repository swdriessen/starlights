namespace Starlights.RuleSets.DND5E5.Building;

// Non-applied typed declaration path. It is not by itself proof of a selection.
internal sealed class AuthoredOwnerPath
{
    internal AuthoredOwnerPath(string rootElementId, IReadOnlyList<AuthoredOwnerEdge> edges, string decisionRuleId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootElementId);
        ArgumentNullException.ThrowIfNull(edges);
        ArgumentException.ThrowIfNullOrWhiteSpace(decisionRuleId);
        if (edges.Count > 30)
        {
            throw new ArgumentException("The authored owner path exceeds supported depth.", nameof(edges));
        }
        var ancestors = new HashSet<string>(StringComparer.Ordinal) { rootElementId };
        for (var index = 0; index < edges.Count; index++)
        {
            var edge = edges[index];
            if (edge is null || edge.Kind is not ("grant" or "option" or "answer")
                || string.IsNullOrWhiteSpace(edge.Id) || string.IsNullOrWhiteSpace(edge.TargetElementId)
                || edge.Kind == "option" && index != 0 || !ancestors.Add(edge.TargetElementId))
            {
                throw new ArgumentException("The authored owner path is invalid or recursive.", nameof(edges));
            }
        }
        RootElementId = rootElementId;
        Edges = Array.AsReadOnly(edges.ToArray());
        DecisionRuleId = decisionRuleId;
    }

    internal string RootElementId { get; }
    internal IReadOnlyList<AuthoredOwnerEdge> Edges { get; }
    internal string DecisionRuleId { get; }

    internal bool SamePath(AuthoredOwnerPath other)
    {
        return other is not null && RootElementId == other.RootElementId
            && DecisionRuleId == other.DecisionRuleId && Edges.SequenceEqual(other.Edges);
    }
}

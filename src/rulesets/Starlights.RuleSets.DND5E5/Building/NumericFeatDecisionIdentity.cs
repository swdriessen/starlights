using System.Security.Cryptography;
using System.Text;

namespace Starlights.RuleSets.DND5E5.Building;

// An opaque index for validated structured owners; possession of an ID is not authorization.
internal static class NumericFeatDecisionIdentity
{
    internal static string OrderKey(NumericFeatDecisionFacts.Owner owner, string localId)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(localId);
        var result = new StringBuilder("numeric-feat-owner-v1;");
        Append(result, owner.RootElementId);
        foreach (var edge in owner.Edges)
        {
            Append(result, edge.Kind);
            Append(result, edge.RuleId);
            Append(result, edge.ElementId);
            Append(result, edge.EntryId?.ToString("D"));
        }
        Append(result, localId);
        return result.ToString();
    }

    internal static string Id(NumericFeatDecisionFacts.Owner owner, string localId)
    {
        var bytes = Encoding.UTF8.GetBytes(OrderKey(owner, localId));
        return "dnd5e5.numeric.v1." + Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    private static void Append(StringBuilder target, string? value)
    {
        if (value is null)
        {
            target.Append("-;");
        }
        else
        {
            target.Append(value.Length).Append(':').Append(value).Append(';');
        }
    }
}

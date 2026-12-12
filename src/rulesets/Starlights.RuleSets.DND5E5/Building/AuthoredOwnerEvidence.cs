using System.Text.Json.Serialization;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

// Creation of either variant must be authorized by the corresponding transaction.
[JsonConverter(typeof(AuthoredOwnerEvidenceJsonConverter))]
internal sealed class AuthoredOwnerEvidence
{
    private AuthoredOwnerEvidence(string kind, AuthoredOwnerPath path, string? grantId, string? grantTargetElementId)
    {
        Kind = kind;
        Path = path;
        GrantId = grantId;
        GrantTargetElementId = grantTargetElementId;
    }

    internal string Kind { get; }
    internal AuthoredOwnerPath Path { get; }
    internal string? GrantId { get; }
    internal string? GrantTargetElementId { get; }

    internal static AuthoredOwnerEvidence Captured(AuthoredOwnerPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return new("captured-selection", path, null, null);
    }

    internal static AuthoredOwnerEvidence LegacyBaseline(AuthoredOwnerPath path, string grantId, string grantTargetElementId)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(grantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(grantTargetElementId);
        return new("legacy-validation-baseline", path, grantId, grantTargetElementId);
    }

    // Checks declarations only, never current qualification or transaction authority.
    internal void ValidateDeclarations(ContentPack pack, CharacterContentBinding pin, string classElementId)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(pin);
        if (pack.PackId != pin.PackId || pack.Version != pin.PackVersion
            || Path.RootElementId != pin.CharacterElementId
            || !pack.Elements.TryGetValue(Path.RootElementId, out var owner)
            || !pack.Elements.TryGetValue(classElementId, out var selectedClass)
            || selectedClass.Type != "class")
        {
            throw Invalid();
        }
        foreach (var edge in Path.Edges)
        {
            if (!pack.Elements.TryGetValue(edge.TargetElementId, out var target))
            {
                throw Invalid();
            }
            var matches = edge.Kind switch
            {
                "grant" => owner.Rules.Count(rule => rule.Id == edge.Id && rule.Kind == "grant"
                    && rule.Target == target.Id),
                "option" => owner.CharacterOptions.SelectMany(group => group.Offers)
                    .Count(offer => offer.Id == edge.Id && offer.TargetElementId == target.Id),
                "answer" => owner.Rules.OfType<SelectionContentRule>()
                    .Count(rule => rule.Id == edge.Id && rule.Count > 0 && ContentPack.Matches(rule, target)),
                _ => 0
            };
            if (matches != 1)
            {
                throw Invalid();
            }
            owner = target;
        }
        if (owner.Rules.OfType<SelectionContentRule>().Count(rule => rule.Id == Path.DecisionRuleId
                && rule.Count > 0 && ContentPack.Matches(rule, selectedClass)) != 1
            || AuthoredHitPointGrantShape.Evaluate(pack, selectedClass).Grant is not { } grant
            || Kind == "legacy-validation-baseline"
                && (grant.Id != GrantId || grant.Target != GrantTargetElementId))
        {
            throw Invalid();
        }
    }

    private static InvalidSavedBuildCompositionException Invalid()
    {
        return new("The retained authored owner evidence conflicts with its pinned declarations.");
    }
}

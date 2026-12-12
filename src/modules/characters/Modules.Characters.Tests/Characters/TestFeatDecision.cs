using Starlights.RuleSets.Core.Progression;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.Modules.Characters.Tests.Characters;

internal static class TestFeatDecision
{
    internal static FeatPrerequisiteEvaluator.DecisionEvidence For(string candidate = "candidate")
    {
        var root = OccurrenceKey.Root("test-character");
        var owner = OccurrenceKey.Answer(root, "origin", "test-origin");
        return new("test-decision", candidate, owner, new HashSet<OccurrenceKey> { root, owner });
    }
}

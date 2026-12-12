using System.Text.Json;
using AwesomeAssertions;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FeatPrerequisiteEvaluatorTests
{
    [TestMethod]
    public void CompositeGrapplerRequirementUsesCharacterLevelAndIndependentScores()
    {
        var requirement = Parse("""
            {"kind":"all","terms":[
              {"kind":"character-level","minimum":4},
              {"kind":"any","terms":[
                {"kind":"ability-score","elementId":"strength","minimum":13},
                {"kind":"ability-score","elementId":"dexterity","minimum":13}
              ]}
            ]}
            """);
        Evaluate(requirement, 4, 12, 13).Should().Be(FeatPrerequisiteEvaluator.State.Eligible);
        Evaluate(requirement, 3, 18, 18).Should().Be(FeatPrerequisiteEvaluator.State.Unmet);
        // A hypothetical +1 from the candidate itself is not part of this prerequisite input.
        Evaluate(requirement, 4, 12, 12).Should().Be(FeatPrerequisiteEvaluator.State.Unmet);
        Evaluate(requirement, 4, 12, null).Should().Be(FeatPrerequisiteEvaluator.State.Unresolved);
        Evaluate(requirement, 3, null, null).Should().Be(FeatPrerequisiteEvaluator.State.Unmet);
        Evaluate(requirement, null, 13, null).Should().Be(FeatPrerequisiteEvaluator.State.Unresolved);
    }

    [TestMethod]
    public void FeaturePrerequisiteDistinguishesFalseFromUnavailableAndAnyCanResolve()
    {
        var requirement = Parse("""
            {"kind":"any","terms":[
              {"kind":"feature","elementId":"spellcasting"},
              {"kind":"ability-score","elementId":"strength","minimum":13}
            ]}
            """);
        FeatPrerequisiteEvaluator.State Evaluate(bool? feature, int? strength, bool includeFeature = true)
            {
                return FeatPrerequisiteEvaluator.Evaluate(requirement, 4,
                        new Dictionary<string, int?> { ["strength"] = strength },
                        includeFeature ? new Dictionary<string, bool?> { ["spellcasting"] = feature } : new(),
                        TestFeatDecision.For());
            }

        Evaluate(false, 12).Should().Be(FeatPrerequisiteEvaluator.State.Unmet);
        Evaluate(null, 12).Should().Be(FeatPrerequisiteEvaluator.State.Unresolved);
        Evaluate(false, 12, false).Should().Be(FeatPrerequisiteEvaluator.State.Unresolved);
        Evaluate(true, null).Should().Be(FeatPrerequisiteEvaluator.State.Eligible);
        Evaluate(null, 13).Should().Be(FeatPrerequisiteEvaluator.State.Eligible);
    }

    private static FeatPrerequisiteEvaluator.State Evaluate(
        FeatDefinitionProperty.Requirement requirement, int? level, int? strength, int? dexterity)
    {
        return FeatPrerequisiteEvaluator.Evaluate(requirement, level,
                new Dictionary<string, int?> { ["strength"] = strength, ["dexterity"] = dexterity },
                new Dictionary<string, bool?>(), TestFeatDecision.For());
    }

    private static FeatDefinitionProperty.Requirement Parse(string prerequisite)
    {
        var json = $$"""
            {"kind":"feat-definition","category":"general","repeatability":{"kind":"once"},
             "prerequisite":{{prerequisite}},"effects":[]}
            """;
        using var document = JsonDocument.Parse(json);
        return FeatDefinitionProperty.Parse(document.RootElement).Prerequisite;
    }
}

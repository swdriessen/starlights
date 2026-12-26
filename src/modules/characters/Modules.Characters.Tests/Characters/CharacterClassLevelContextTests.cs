using AwesomeAssertions;
using System.Text.Json;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class CharacterClassLevelContextTests
{
    [TestMethod]
    public void FeatLevelPrerequisiteDistinguishesThresholdAndUnknownLevel()
    {
        using var document = JsonDocument.Parse("""
            {"kind":"feat-definition","category":"epic-boon","repeatability":{"kind":"once"},
             "prerequisite":{"kind":"character-level","minimum":19},"effects":[]}
            """);
        var prerequisite = FeatDefinitionProperty.Parse(document.RootElement).Prerequisite;
        FeatPrerequisiteEvaluator.Evaluate(prerequisite, 19,
            new Dictionary<string, int?>(), new Dictionary<string, bool?>(), TestFeatDecision.For()).Should().Be(FeatPrerequisiteEvaluator.State.Eligible);
        FeatPrerequisiteEvaluator.Evaluate(prerequisite, 18,
            new Dictionary<string, int?>(), new Dictionary<string, bool?>(), TestFeatDecision.For()).Should().Be(FeatPrerequisiteEvaluator.State.Unmet);
        FeatPrerequisiteEvaluator.Evaluate(prerequisite, null,
            new Dictionary<string, int?>(), new Dictionary<string, bool?>(), TestFeatDecision.For()).Should().Be(FeatPrerequisiteEvaluator.State.Unresolved);
    }
}

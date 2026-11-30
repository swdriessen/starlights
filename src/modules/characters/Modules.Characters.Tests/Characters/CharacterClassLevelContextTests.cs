using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class CharacterClassLevelContextTests
{
    [TestMethod]
    public void ProductionContextRequiresSelectedAuthorizedFighterSource()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.3.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var lifecycle = new FighterAdvancementLifecycle(pack,
            pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!);
        var advancement = lifecycle.StartFighter(FighterAdvancementFacts.EmptySuccessor,
            Guid.NewGuid(), "srd521:character:default/class", null);
        var choices = new Dictionary<string, IReadOnlyList<string>>
        {
            ["srd521:character:default/class"] = ["srd521:class:fighter"]
        };
        BuildFacts Facts(IReadOnlyList<string>? sources) => new(choices, new Dictionary<string, int>(),
            [], null, null, sourceIds: sources, advancement: advancement);
        CharacterClassLevelContext.Resolve(Facts(pack.Sources.Keys.ToArray()), pack,
            "srd521:character:default/class")!.CharacterLevel.Should().Be(1);
        CharacterClassLevelContext.Resolve(Facts([]), pack, "srd521:character:default/class").Should().BeNull();
        CharacterClassLevelContext.Resolve(Facts(null), pack, "srd521:character:default/class").Should().BeNull();
    }

    [TestMethod]
    public void SyntheticCompleteClassContextSumsOnlyActiveLevelsWithoutEnablingMulticlass()
    {
        var fighter = new FighterAdvancementFacts.ClassEntry(Guid.NewGuid().ToString("D"),
            "fighter", "fighter-grant", 0, 14, true);
        var rogue = new FighterAdvancementFacts.ClassEntry(Guid.NewGuid().ToString("D"),
            "rogue", "rogue-grant", 1, 5, true);
        CharacterClassLevelContext.Sum([fighter, rogue], true).Should().Be(19);
        CharacterClassLevelContext.Sum([fighter, rogue with { ClassLevel = 4 }], true).Should().Be(18);
        CharacterClassLevelContext.Sum([fighter, rogue with { Active = false }], true).Should().Be(14);
        CharacterClassLevelContext.Sum([fighter, rogue], false).Should().BeNull();
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.3.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var prerequisite = pack.Elements["srd521:epic-boon:truesight"]
            .Property<FeatDefinitionProperty>()!.Prerequisite;
        FeatPrerequisiteEvaluator.Evaluate(prerequisite, CharacterClassLevelContext.Sum([fighter, rogue], true),
            new Dictionary<string, int?>(), new Dictionary<string, bool?>()).Should().Be(FeatPrerequisiteEvaluator.State.Eligible);
        FeatPrerequisiteEvaluator.Evaluate(prerequisite,
            CharacterClassLevelContext.Sum([fighter, rogue with { ClassLevel = 4 }], true),
            new Dictionary<string, int?>(), new Dictionary<string, bool?>()).Should().Be(FeatPrerequisiteEvaluator.State.Unmet);
        FeatPrerequisiteEvaluator.Evaluate(prerequisite, CharacterClassLevelContext.Sum([fighter, rogue], false),
            new Dictionary<string, int?>(), new Dictionary<string, bool?>()).Should().Be(FeatPrerequisiteEvaluator.State.Unresolved);
        Action excessive = () => CharacterClassLevelContext.Sum([fighter, rogue with { ClassLevel = 7 }], true);
        excessive.Should().Throw<InvalidSavedBuildCompositionException>();
        Action invalid = () => CharacterClassLevelContext.Sum([fighter with { ClassLevel = 0 }], true);
        invalid.Should().Throw<InvalidSavedBuildCompositionException>();
        Action duplicate = () => CharacterClassLevelContext.Sum([fighter, fighter], true);
        duplicate.Should().Throw<InvalidSavedBuildCompositionException>();
    }
}

// Existing lifecycle tests supply the same immutable advancement facts as the
// selected Fighter context; production creates this evidence from actual facts.
internal static class QualifiedNumericFixtureContext
{
    internal static FighterAdvancementFacts SetQualifiedAbilityIncrease(this FighterAdvancementLifecycle lifecycle,
        FighterAdvancementFacts facts, string selectionId, string featId, string childDecisionId,
        IReadOnlyList<FighterAdvancementFacts.AbilityIncrease> increases,
        FighterFeatQualification.Result qualification, FighterAdvancementLifecycle.ClassChoiceProjection parent)
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.1.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var choices = new Dictionary<string, IReadOnlyList<string>>
        {
            ["srd521:character:default/class"] = ["srd521:class:fighter"]
        };
        var build = new BuildFacts(choices, new Dictionary<string, int>(), [], null, null,
            sourceIds: pack.Sources.Keys.ToArray(), advancement: facts);
        return lifecycle.SetQualifiedAbilityIncrease(facts, selectionId, featId, childDecisionId, increases,
            qualification, parent, CharacterClassLevelContext.Resolve(build, pack, "srd521:character:default/class"));
    }
}

using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;
using State = Starlights.RuleSets.DND5E5.Building.FeatPrerequisiteEvaluator.State;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterFeatQualificationTests
{
    [TestMethod]
    public void QualificationSeparatesCategoryPrerequisitesAndRepeatability()
    {
        var pack = Pack();
        FeatDefinitionProperty Feat(string id) => pack.Elements[id].Property<FeatDefinitionProperty>()!;
        const string asi = "srd521:general-feat:ability-score-improvement";
        const string alert = "srd521:origin-feat:alert";
        const string grappler = "srd521:general-feat:grappler";
        const string spellRecall = "srd521:epic-boon:spell-recall";
        var abilities = new Dictionary<string, int?>
        {
            ["srd521:ability:strength"] = null, ["srd521:ability:dexterity"] = 12
        };
        var features = new Dictionary<string, bool?>();
        FighterFeatQualification.Result Evaluate(string id, string scope, int? level,
            params FighterFeatQualification.AcquiredFeat[] others)
            => FighterFeatQualification.Evaluate(id, Feat(id), scope, level, abilities, features, others);

        Evaluate(asi, "any", 3).State.Should().Be(State.Unmet);
        Evaluate(asi, "any", 4, new FighterFeatQualification.AcquiredFeat(asi, true)).State.Should().Be(State.Eligible);
        Evaluate(asi, "fighting-style", 4).Reasons.Should().Contain(reason => reason.Code == "feat.category-unmet");
        Evaluate(alert, "any", 4, new FighterFeatQualification.AcquiredFeat(alert, true)).State.Should().Be(State.Unmet);
        Evaluate(alert, "any", 4, new FighterFeatQualification.AcquiredFeat(alert, null)).State.Should().Be(State.Unresolved);
        Evaluate(alert, "any", 4, new FighterFeatQualification.AcquiredFeat(alert, false)).State.Should().Be(State.Eligible);
        Evaluate(grappler, "any", 4).State.Should().Be(State.Unresolved);
        abilities["srd521:ability:strength"] = 13;
        Evaluate(grappler, "any", 4).State.Should().Be(State.Eligible);
        Evaluate(spellRecall, "any", 19).State.Should().Be(State.Unresolved);
        features["srd521:feature:spellcasting"] = false;
        Evaluate(spellRecall, "any", 19).State.Should().Be(State.Unmet);
        features["srd521:feature:spellcasting"] = true;
        Evaluate(spellRecall, "any", 19).State.Should().Be(State.Eligible);
    }

    [TestMethod]
    public void MissingDifferentChoiceDependencyIsUnresolvedNotARepeatabilityGuess()
    {
        const string magic = "srd521:origin-feat:magic-initiate";
        var feat = Pack().Elements[magic].Property<FeatDefinitionProperty>()!;
        var abilities = new Dictionary<string, int?>();
        var features = new Dictionary<string, bool?>();
        FighterFeatQualification.Evaluate(magic, feat, "any", 1, abilities, features, [])
            .State.Should().Be(State.Eligible);
        var repeat = FighterFeatQualification.Evaluate(magic, feat, "any", 1, abilities, features, [new(magic, true)]);
        repeat.State.Should().Be(State.Unresolved);
        repeat.Reasons.Should().ContainSingle(reason => reason.Code == "feat.repeatability-unresolved");
    }

    private static ContentPack Pack()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.1.0.json")!;
        var interpreter = new ContentPackInterpreter();
        return interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
    }
}

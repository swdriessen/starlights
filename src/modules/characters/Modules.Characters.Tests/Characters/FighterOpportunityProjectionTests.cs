using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterOpportunityProjectionTests
{
    [TestMethod]
    public void OpportunitiesFollowPinnedThresholdsAndRetainStableIdentitiesAcrossLevelChanges()
    {
        var (lifecycle, started) = Fixture();
        var entry = started.Entries.Single().EntryId;
        var high = lifecycle.SetFighterLevel(started, entry, 20,
            Enumerable.Range(2, 19).Select(level => new FighterAdvancementLifecycle.FixedGainIntent(
                level, FighterAdvancementFacts.HitPointGainMethod.Fixed)).ToArray(), null);
        var opportunities = lifecycle.ProjectClassOpportunities(high);
        opportunities.Select(value => value.GrantingClassLevel).Should().Equal(3, 4, 6, 8, 12, 14, 16, 19);
        opportunities.Where(value => value.DecisionId == "advancement")
            .Should().OnlyContain(value => value.FeatCategoryScope == "any" && value.Count == 1);
        opportunities.Should().OnlyHaveUniqueItems(value => value.SelectionId);
        foreach (var opportunity in opportunities)
        {
            FighterChoiceIdentity.TryReadSelection(opportunity.SelectionId, out var origin).Should().BeTrue();
            origin!.GrantPath.Should().Equal(opportunity.GrantPath);
            origin.DecisionId.Should().Be(opportunity.DecisionId);
            origin.EntryId.ToString("D").Should().Be(entry);
        }

        var lowered = lifecycle.SetFighterLevel(high, entry, 2, [], null);
        lifecycle.ProjectClassOpportunities(lowered).Should().BeEmpty();
        var restored = lifecycle.SetFighterLevel(lowered, entry, 20, [], null);
        lifecycle.ProjectClassOpportunities(restored).Should().BeEquivalentTo(opportunities);
    }

    [TestMethod]
    public void ChampionOpportunityIsConditionalOnAnIndependentlyQualifiedParent()
    {
        var (lifecycle, started) = Fixture();
        var entry = started.Entries.Single().EntryId;
        var high = lifecycle.SetFighterLevel(started, entry, 7,
            Enumerable.Range(2, 6).Select(level => new FighterAdvancementLifecycle.FixedGainIntent(
                level, FighterAdvancementFacts.HitPointGainMethod.Fixed)).ToArray(), null);
        lifecycle.ProjectClassOpportunities(high).Should().NotContain(value => value.DecisionId == "fighting-style");
        var withParent = new FighterAdvancementFacts(2, high.Entries,
            [new(entry, ["srd521:class:fighter", "class-level:3"], "subclass",
                ["srd521:subclass:champion"])], high.HitPointGains, []);
        var opportunities = lifecycle.ProjectClassOpportunities(withParent);
        var parent = opportunities.Single(value => value.DecisionId == "subclass");
        var dependent = opportunities.Single(value => value.DecisionId == "fighting-style");
        dependent.GrantingClassLevel.Should().Be(7);
        dependent.FeatCategoryScope.Should().Be("fighting-style");
        dependent.ParentRequiringQualification.Should().Be(parent.SelectionId);
        var reduced = lifecycle.SetFighterLevel(withParent, entry, 6, [], null);
        lifecycle.ProjectClassOpportunities(reduced).Should().NotContain(value => value.DecisionId == "fighting-style");
        var restored = lifecycle.SetFighterLevel(reduced, entry, 7, [], null);
        lifecycle.ProjectClassOpportunities(restored).Single(value => value.DecisionId == "fighting-style")
            .Should().BeEquivalentTo(dependent);
    }

    private static (FighterAdvancementLifecycle Lifecycle, FighterAdvancementFacts Started) Fixture()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.1.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var lifecycle = new FighterAdvancementLifecycle(pack,
            pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!);
        var started = lifecycle.StartFighter(FighterAdvancementFacts.EmptySuccessor, Guid.NewGuid(),
            "srd521:character:default/class", null);
        return (lifecycle, started);
    }
}

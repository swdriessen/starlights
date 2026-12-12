using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class AuthoredDefenseStyleTests
{
    private const string _root = "srd521:character:authored-fighter";
    private const string _fighter = $"{_root}/class/srd521:class:fighter";
    private const string _defense = "srd521:fighting-style:defense";
    private const string _style = $"{_fighter}/fighting-style";
    private const string _equipment = $"{_fighter}/equipment";
    private const string _resource = "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json";

    [TestMethod]
    public void ActualStyleSelectionAndClaimedArmorContributeOnlyWhileWorn()
    {
        // arrange - read the real immutable new pin, not old F05 content.
        var (rules, composition) = NewBuild();
        BuildRules.Facts(composition).Choices.Should().BeEmpty();
        BuildRules.Facts(composition).Receipts.Should().BeEmpty();
        composition = rules.RecordChoice(composition, $"{_root}/class", ["srd521:class:fighter"]);
        var view = rules.View(composition);
        view.Occurrences.Should().Contain(occurrence => occurrence.Element.Id == "srd521:feature:fighting-style"
            && occurrence.Path == $"{_fighter}/fighting-style-feature");
        var candidate = view.Selections.Single(selection => selection.Id == _style).CandidateResults
            .Single(option => option.Element.Id == _defense);
        candidate.Element.Id.Should().Be(_defense);
        candidate.Eligibility.State.Should().Be(EligibilityState.Eligible);
        candidate.Element.Property<FeatDefinitionProperty>()!.BenefitsComplete.Should().BeTrue();
        candidate.Element.Property<FeatDefinitionProperty>()!.Repeat.Kind.Should().Be("once");
        composition = rules.ChangeAbilityGeneration(composition, "physical-dice", false);
        composition = rules.AssignAbilities(composition, new Dictionary<string, int> { ["dexterity"] = 16 });
        var unarmored = rules.View(composition).Statistics.Single(statistic => statistic.Id == "armor-class").Value;
        var beforeClaim = composition;
        Action unowned = () => rules.Equip(beforeClaim, $"{_equipment}/item-0", null);
        unowned.Should().Throw<ArgumentException>();

        // act and assert - choosing is not claiming, and ownership is not wearing.
        composition = rules.RecordChoice(composition, _equipment, ["srd521:fighter-package:b"]);
        BuildRules.Facts(composition).Receipts.Should().BeEmpty();
        composition = rules.ClaimEquipment(composition, _equipment);
        var receipt = BuildRules.Facts(composition).Receipts.Single();
        receipt.OptionId.Should().Be("srd521:fighter-package:b");
        receipt.Gold.Should().Be(11);
        receipt.Items.Select(item => (item.ElementId, item.Quantity)).Should().BeEquivalentTo(
            [("srd521:item:studded-leather", 1), ("srd521:item:scimitar", 1), ("srd521:item:shortsword", 1),
             ("srd521:item:longbow", 1), ("srd521:item:arrows", 20), ("srd521:item:quiver", 1),
             ("srd521:item:dungeoneers-pack", 1)]);
        rules.ClaimEquipment(composition, _equipment).Should().BeSameAs(composition);
        var scimitarId = receipt.Items.Single(item => item.ElementId == "srd521:item:scimitar").Id;
        Action legacyWeaponAllocation = () => rules.Equip(composition, null, scimitarId);
        legacyWeaponAllocation.Should().Throw<CharacterDependencyUnavailableException>();
        var armorId = receipt.Items.Single(item => item.ElementId == "srd521:item:studded-leather").Id;
        BuildRules.Facts(composition).ArmorId.Should().BeNull();
        composition = rules.Equip(composition, armorId, null);
        rules.View(composition).Statistics.Single(statistic => statistic.Id == "armor-class").Value.Should().Be(15);
        composition = rules.RecordChoice(composition, _style, [_defense]);
        var armored = rules.View(composition).Statistics.Single(statistic => statistic.Id == "armor-class");
        armored.Value.Should().Be(16);
        armored.Sources.Should().Contain($"{_style}/{_defense}/armor");
        rules.View(composition).Selections.Single(selection => selection.Id == _style).AnswerStatuses
            .Should().ContainSingle(answer => answer.State == AnswerState.Active);
        var saved = (CharacterComposition)composition;
        var facts = BuildRules.Facts(saved);
        var removed = new CharacterComposition(saved.Build,
            new BuildFacts(facts.Choices, facts.Inputs, [], facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, facts.WeaponAllocations)
            { AuthoredAdvancement = facts.AuthoredAdvancement, FeatAbilityDecisions = facts.FeatAbilityDecisions });
        var staleView = rules.View(removed);
        var unresolved = staleView.Statistics.Single(statistic => statistic.Id == "armor-class");
        unresolved.Value.Should().BeNull();
        unresolved.Sources.Should().NotContain("unarmored").And.NotContain($"{_style}/{_defense}/armor");
        staleView.ReadinessIssues.Should().Contain(issue => issue.Code == "calculation.unresolved"
            && issue.Subject.Id == "armor-class");
        staleView.SheetReady.Should().BeFalse();
        composition = rules.Equip(composition, null, null);
        var bare = rules.View(composition).Statistics.Single(statistic => statistic.Id == "armor-class");
        bare.Value.Should().Be(unarmored);
        bare.Sources.Should().NotContain($"{_style}/{_defense}/armor");
        composition = rules.Equip(composition, armorId, null);
        composition = rules.RecordChoice(composition, _style, []);
        rules.View(composition).Statistics.Single(statistic => statistic.Id == "armor-class").Value.Should().Be(15);
        BuildRules.Facts(composition).Receipts.Should().ContainSingle();
    }

    [TestMethod]
    public void RealDefenseCannotApplyWithoutIndependentlyGrantedFeature()
    {
        // Test-only missing prerequisite; never rewrite published pack bytes.
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(_resource)!;
        var json = JsonNode.Parse(stream)!;
        var fighterRules = json["elements"]!.AsArray()
            .Single(element => (string?)element!["id"] == "srd521:class:fighter")!["rules"]!.AsArray();
        fighterRules.Remove(fighterRules.Single(rule => (string?)rule!["id"] == "fighting-style-feature"));
        var (rules, composition) = NewBuild(json.ToJsonString());
        composition = rules.RecordChoice(composition, $"{_root}/class", ["srd521:class:fighter"]);
        rules.View(composition).Selections.Single(selection => selection.Id == _style).CandidateResults
            .Single(option => option.Element.Id == _defense).Eligibility.State.Should().Be(EligibilityState.Unresolved);
        Action select = () => rules.RecordChoice(composition, _style, [_defense]);
        select.Should().Throw<ArgumentException>();
        rules.View(composition).Occurrences.Should().NotContain(item => item.Element.Id == _defense);
    }

    [TestMethod]
    public void MissingDexterityKeepsStuddedLeatherAndDefenseArmorClassUnresolved()
    {
        var (rules, composition) = NewBuild();
        composition = rules.RecordChoice(composition, $"{_root}/class", ["srd521:class:fighter"]);
        composition = rules.ChangeAbilityGeneration(composition, "physical-dice", false);
        composition = rules.AssignAbilities(composition, rules.View(composition).Abilities
            .Where(ability => ability.Id != "dexterity")
            .ToDictionary(ability => ability.Id, _ => 10, StringComparer.Ordinal));
        composition = rules.RecordChoice(composition, _equipment, ["srd521:fighter-package:b"]);
        composition = rules.ClaimEquipment(composition, _equipment);
        var armorId = BuildRules.Facts(composition).Receipts.Single().Items
            .Single(item => item.ElementId == "srd521:item:studded-leather").Id;

        composition = rules.Equip(composition, armorId, null);
        var withoutDexterity = rules.View(composition);
        withoutDexterity.Statistics.Single(statistic => statistic.Id == "armor-class").Value.Should().BeNull();
        withoutDexterity.ReadinessIssues.Should().Contain(issue => issue.Subject.Id == "armor-class");

        composition = rules.RecordChoice(composition, _style, [_defense]);
        var withDefense = rules.View(composition);
        withDefense.Selections.Single(selection => selection.Id == _style).AnswerStatuses
            .Should().ContainSingle(answer => answer.State == AnswerState.Active);
        withDefense.Statistics.Single(statistic => statistic.Id == "armor-class").Value.Should().BeNull();
        withDefense.ReadinessIssues.Should().Contain(issue => issue.Subject.Id == "armor-class");
    }

    private static (BuildRules Rules, ICharacterComposition Composition) NewBuild(string? json = null)
    {
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(_resource)!;
        var pack = interpreter.Interpret(json is null ? reader.Read(stream) : reader.Read(json));
        var binding = new CharacterContentBinding(pack.PackId, pack.Version, _root);
        var rules = new BuildRules(pack, binding);
        return (rules, rules.Initialize(binding));
    }
}

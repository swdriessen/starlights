using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.Modules.Characters.Tests.Characters.Migration;

/// <summary>
/// Verifies allocation readiness without inventing hand intent or changing retained ownership.
/// </summary>
[TestClass]
public sealed class FighterWeaponReadinessTests
{
    private const string _root = "srd521:character:default";

    /// <summary>
    /// Verifies missing body or hand intent produces readiness issues rather than reference corruption.
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void MissingHands_AreReadiness_NotReferenceCorruption_AndNeverAutoAssigned(bool human)
    {
        var (rules, provider, composition) = Fixture(human);
        var before = JsonSerializer.Serialize(composition);
        var view = rules.View(composition);
        var issue = view.ReadinessIssues.Single(value => value.Code == "weapon.wield-intent-required");
        issue.Subject.Kind.Should().Be("owned-item");
        issue.Subject.Id.Should().Be("sword-owned");
        view.SheetReady.Should().BeFalse();
        view.ReadinessIssues.Should().NotContain(value => value.Code == "weapon.reference-unresolved");
        BuildRules.Facts(composition).WieldIntents.Should().BeEmpty();
        JsonSerializer.Serialize(composition).Should().Be(before);
        if (human)
        {
            var assigned = provider.Apply(composition, new FighterWieldCommand("sword-owned", ["left", "right"]));
            rules.View(assigned).ReadinessIssues.Should().NotContain(value =>
                value.Code == "weapon.wield-intent-required" || value.Code == "wield.context-unavailable");
        }
        else
        {
            view.ReadinessIssues.Should().Contain(value => value.Code == "wield.context-unavailable");
        }
    }

    /// <summary>
    /// Verifies excluded Sources retain declared ownership and restore the original hand intent.
    /// </summary>
    [TestMethod]
    public void SourceExclusion_RetainsOwnedWeaponAndHandIntent_WithoutReferenceBlocker()
    {
        var (rules, provider, before) = Fixture(true);
        var assigned = provider.Apply(before, new FighterWieldCommand("sword-owned", ["left", "right"]));
        var excluded = rules.SetSourceRestrictions(assigned, []);
        var json = JsonSerializer.Serialize(excluded);
        var view = rules.View(excluded);
        view.ReadinessIssues.Should().Contain(value => value.Code == "weapon.wield-intent-required");
        view.ReadinessIssues.Should().Contain(value => value.Code == "wield.context-unavailable");
        view.ReadinessIssues.Should().NotContain(value => value.Code == "weapon.reference-unresolved");
        var retained = BuildRules.Facts(excluded);
        retained.WeaponId.Should().Be("sword-owned");
        retained.WieldIntents.Should().ContainSingle().Which.HandIds.Should().Equal("left", "right");
        retained.Receipts.Should().Equal(BuildRules.Facts(assigned).Receipts);
        JsonSerializer.Serialize(excluded).Should().Be(json);
        var restored = rules.SetSourceRestrictions(excluded, ["source:srd-5.2.1"]);
        rules.View(restored).ReadinessIssues.Should().NotContain(value => value.Code == "weapon.wield-intent-required");
    }

    /// <summary>
    /// Distinguishes an absent allocation from an invalid owned weapon reference.
    /// </summary>
    [TestMethod]
    [DataRow(null)]
    [DataRow("missing-owned")]
    [DataRow("tool-owned")]
    public void MissingAllocationAndBadReferences_HaveDistinctReadiness(string? weapon)
    {
        var (rules, _, composition) = Fixture(true);
        var facts = BuildRules.Facts(composition);
        var changed = Compose(new(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, weapon,
            facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, facts.Advancement, facts.WieldIntents));
        var issues = rules.View(changed).ReadinessIssues;
        issues.Should().NotContain(value => value.Code == "weapon.wield-intent-required");
        if (weapon is null)
        {
            issues.Should().NotContain(value => value.Code == "weapon.reference-unresolved");
        }
        else
        {
            issues.Should().ContainSingle(value => value.Code == "weapon.reference-unresolved")
                .Which.Subject.Id.Should().Be(weapon);
        }
    }

    private static (BuildRules Rules, CharacterAdvancementCapabilityProvider Provider, ICharacterComposition Composition)
        Fixture(bool human)
    {
        using var stream = typeof(ContentPackInterpreter).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.3.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var binding = new CharacterContentBinding(pack.PackId, pack.Version, _root);
        var rules = new BuildRules(pack, binding);
        var provider = new CharacterAdvancementCapabilityProvider(
            new("DND5E5", pack.PackId, pack.Version, _root, "character-advancement", 1),
            pack.RawPackSha256, pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!, pack);
        var original = rules.Initialize(binding);
        if (human)
        {
            original = rules.RecordChoice(original, $"{_root}/species", ["srd521:species:human"]);
        }
        var facts = BuildRules.Facts(original);
        var composition = Compose(new(facts.Choices, facts.Inputs,
            [new("fixture-package", "srd521:fighter-package:a", 0,
                [new("sword-owned", "srd521:item:greatsword", 1),
                 new("tool-owned", "srd521:gaming-set:dice", 1)])],
            null, "sword-owned", facts.AbilityGeneration, facts.OptionOverrides,
            facts.SourceIds, facts.Advancement, facts.WieldIntents));
        return (rules, provider, composition);
    }

    private static CharacterComposition Compose(BuildFacts facts)
    {
        return new(new("awaiting-choices"), facts);
    }
}

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class F05SuccessorContentArtifactTests
{
    private const string OldDigest = "0739FCA0A30F7D2051252E102D0EEFE786D4A1E15920F5AA56E647CACC7F380D";
    private const string SuccessorDigest = "F71B71F81E55BE47B72C326DC2AFC2176563427EF26507E91A5E1F91418FD1A4";
    private const string ContentDirectory = "src/rulesets/Starlights.RuleSets.DND5E5/Content";
    private const string SuccessorFile = "srd-5.2.1-f05-1.1.0.json";

    [TestMethod]
    public void EmbeddedSuccessorMatchesReviewedSourceAndStrictReaderDigest()
    {
        var source = File.ReadAllBytes(ContentPath(SuccessorFile));
        using var resource = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.1.0.json");
        resource.Should().NotBeNull();
        using var buffer = new MemoryStream();
        resource!.CopyTo(buffer);
        buffer.ToArray().Should().Equal(source);
        Convert.ToHexString(SHA256.HashData(buffer.ToArray())).Should().Be(SuccessorDigest);
        buffer.Position = 0;
        var interpreter = new ContentPackInterpreter();
        var document = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(buffer);
        document.RawPackSha256.Should().Be(SuccessorDigest);
        interpreter.Interpret(document).RawPackSha256.Should().Be(SuccessorDigest);
    }

    [TestMethod]
    public void StrictReaderAndInterpreterLoadTheSourceArtifactWithAllSeventeenTypedFeats()
    {
        using var stream = File.OpenRead(ContentPath(SuccessorFile));
        var interpreter = new ContentPackInterpreter();
        var document = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream);
        var pack = interpreter.Interpret(document);

        pack.PackId.Should().Be("srd-5.2.1-f05");
        pack.Version.Should().Be("1.1.0");
        pack.RawPackSha256.Should().Be(SuccessorDigest);
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(ContentPath(SuccessorFile))))
            .Should().Be(SuccessorDigest);
        pack.Elements.Values.Should().OnlyContain(element => element.SourceId == "source:srd-5.2.1");

        var feats = pack.Elements.Values.Where(element => element.Property<FeatDefinitionProperty>() is not null).ToArray();
        feats.Should().HaveCount(17);
        feats.Select(element => element.Name).Should().BeEquivalentTo(
            "Alert", "Magic Initiate", "Savage Attacker", "Skilled", "Ability Score Improvement", "Grappler",
            "Archery", "Defense", "Great Weapon Fighting", "Two-Weapon Fighting", "Boon of Combat Prowess",
            "Boon of Dimensional Travel", "Boon of Fate", "Boon of Irresistible Offense",
            "Boon of Spell Recall", "Boon of the Night Spirit", "Boon of Truesight");
        feats.Count(element => element.Property<FeatDefinitionProperty>()!.Category == "origin").Should().Be(4);
        feats.Count(element => element.Property<FeatDefinitionProperty>()!.Category == "general").Should().Be(2);
        feats.Count(element => element.Property<FeatDefinitionProperty>()!.Category == "fighting-style").Should().Be(4);
        feats.Count(element => element.Property<FeatDefinitionProperty>()!.Category == "epic-boon").Should().Be(7);
        pack.Elements.Values.Count(element => element.Type == "skill").Should().Be(18);
        pack.Elements.Values.Count(element => element.Type == "tool").Should().Be(37);
        pack.Elements.Values.Where(element => element.Type == "skill").Select(element => element.Name)
            .Should().BeEquivalentTo(
                "Acrobatics", "Animal Handling", "Arcana", "Athletics", "Deception", "History", "Insight",
                "Intimidation", "Investigation", "Medicine", "Nature", "Perception", "Performance",
                "Persuasion", "Religion", "Sleight of Hand", "Stealth", "Survival");
        pack.Elements.Values.Where(element => element.Type == "tool").Select(element => element.Name)
            .Should().BeEquivalentTo(
                "Alchemist's Supplies", "Brewer's Supplies", "Calligrapher's Supplies", "Carpenter's Tools",
                "Cartographer's Tools", "Cobbler's Tools", "Cook's Utensils", "Glassblower's Tools",
                "Jeweler's Tools", "Leatherworker's Tools", "Mason's Tools", "Painter's Supplies",
                "Potter's Tools", "Smith's Tools", "Tinker's Tools", "Weaver's Tools", "Woodcarver's Tools",
                "Disguise Kit", "Forgery Kit", "Herbalism Kit", "Navigator's Tools", "Poisoner's Kit",
                "Thieves' Tools", "Dice", "Dragonchess", "Playing Cards", "Three-Dragon Ante", "Bagpipes",
                "Drum", "Dulcimer", "Flute", "Horn", "Lute", "Lyre", "Pan Flute", "Shawm", "Viol");

        var versatile = pack.Elements["srd521:species:human"].Rules.Single(rule => rule.Id == "versatile");
        feats.Where(element => element.Type == "origin-feat")
            .Should().OnlyContain(element => ContentPack.Matches(versatile, element));
        pack.Elements["srd521:class:fighter"].Rules.Should().Contain(rule =>
            rule.Id == "fighting-style-feature" && rule.Target == "srd521:feature:fighting-style");
    }

    [TestMethod]
    public void FeatDeclarationsPreservePrerequisitesDecisionsAndConditionalEffects()
    {
        var pack = ReadPack();
        FeatDefinitionProperty Feat(string id) => pack.Elements[id].Property<FeatDefinitionProperty>()!;
        var asi = Feat("srd521:general-feat:ability-score-improvement");
        asi.Repeat.Kind.Should().Be("repeatable");
        asi.Prerequisite.Kind.Should().Be("character-level");
        asi.Prerequisite.Minimum.Should().Be(4);
        asi.AbilityIncrease!.Maximum.Should().Be(20);
        asi.AbilityIncrease.AbilityIds.Should().HaveCount(6);
        asi.AbilityIncrease.Options.Should().BeEquivalentTo(new[]
        {
            new FeatDefinitionProperty.AbilityOption(1, 2), new FeatDefinitionProperty.AbilityOption(2, 1)
        });

        var grappler = Feat("srd521:general-feat:grappler");
        grappler.Prerequisite.Kind.Should().Be("all");
        grappler.Prerequisite.Terms[0].Minimum.Should().Be(4);
        grappler.Prerequisite.Terms[1].Kind.Should().Be("any");
        grappler.Prerequisite.Terms[1].Terms.Select(term => (term.ElementId, term.Minimum)).Should().BeEquivalentTo(
            new[] { (ElementId: "srd521:ability:strength", Minimum: (int?)13), (ElementId: "srd521:ability:dexterity", Minimum: (int?)13) });
        grappler.AbilityIncrease!.AbilityIds.Should().Equal("srd521:ability:strength", "srd521:ability:dexterity");
        pack.Elements["srd521:general-feat:grappler"].Entries.Single(entry => entry.Id == "punch-and-grab")
            .Description.Should().Contain("Attack action on your turn");

        var styles = pack.Elements.Values.Where(element => element.Type == "fighting-style").ToArray();
        styles.Should().OnlyContain(element =>
            element.Property<FeatDefinitionProperty>()!.Prerequisite.Kind == "feature"
            && element.Property<FeatDefinitionProperty>()!.Prerequisite.ElementId == "srd521:feature:fighting-style");
        Feat("srd521:fighting-style:archery").Effects.OfType<FeatDefinitionProperty.RangedWeaponAttackBonus>()
            .Should().ContainSingle(effect => effect.Value == 2);
        Feat("srd521:fighting-style:two-weapon-fighting").Effects
            .OfType<FeatDefinitionProperty.LightWeaponExtraDamageAbilityModifier>().Should().ContainSingle();
        pack.Elements["srd521:fighting-style:defense"].Rules.Single(rule => rule.Id == "armor")
            .RequiresArmor.Should().BeTrue();

        var boons = pack.Elements.Values.Where(element => element.Type == "epic-boon").ToArray();
        boons.Should().OnlyContain(element => element.Property<FeatDefinitionProperty>()!.Repeat.Kind == "once"
            && element.Property<FeatDefinitionProperty>()!.AbilityIncrease!.Maximum == 30
            && element.Property<FeatDefinitionProperty>()!.AbilityIncrease!.Options.Single().Count == 1
            && element.Property<FeatDefinitionProperty>()!.AbilityIncrease!.Options.Single().Amount == 1);
        foreach (var boon in boons)
        {
            var prerequisite = boon.Property<FeatDefinitionProperty>()!.Prerequisite;
            var terms = prerequisite.Kind == "all" ? prerequisite.Terms : [prerequisite];
            terms.Should().Contain(term => term.Kind == "character-level" && term.Minimum == 19);
            if (boon.Id is not ("srd521:epic-boon:irresistible-offense" or "srd521:epic-boon:spell-recall"))
            {
                boon.Property<FeatDefinitionProperty>()!.AbilityIncrease!.AbilityIds.Should().BeEquivalentTo(
                    "srd521:ability:strength", "srd521:ability:dexterity", "srd521:ability:constitution",
                    "srd521:ability:intelligence", "srd521:ability:wisdom", "srd521:ability:charisma");
            }
        }
        Feat("srd521:epic-boon:irresistible-offense").AbilityIncrease!.AbilityIds
            .Should().Equal("srd521:ability:strength", "srd521:ability:dexterity");
        var recall = Feat("srd521:epic-boon:spell-recall");
        recall.AbilityIncrease!.AbilityIds.Should().Equal(
            "srd521:ability:intelligence", "srd521:ability:wisdom", "srd521:ability:charisma");
        recall.Prerequisite.Terms.Should().Contain(term =>
            term.Kind == "feature" && term.ElementId == "srd521:feature:spellcasting");
        Feat("srd521:epic-boon:truesight").Effects.OfType<FeatDefinitionProperty.Sense>()
            .Should().ContainSingle(effect => effect.Name == "truesight" && effect.RangeFeet == 60);
        var skilled = Feat("srd521:origin-feat:skilled");
        skilled.Repeat.Kind.Should().Be("repeatable");
        skilled.Effects.OfType<FeatDefinitionProperty.ProficiencyChoice>()
            .Should().ContainSingle(effect => effect.Count == 3 && effect.Types.SequenceEqual(new[] { "skill", "tool" }));
        var magic = Feat("srd521:origin-feat:magic-initiate");
        magic.Repeat.Kind.Should().Be("different-choice");
        magic.Repeat.DecisionId.Should().Be("spell-list");
        pack.Elements["srd521:origin-feat:magic-initiate"].Description.Should().Contain("not yet available");
        pack.Elements["srd521:origin-feat:magic-initiate"].Description.Should().Contain("cantrips are learned");
        pack.Elements["srd521:origin-feat:alert"].Entries.Single().Description
            .Should().Contain("same combat").And.Contain("neither of you is Incapacitated");
        pack.Elements["srd521:fighting-style:great-weapon-fighting"].Entries.Single().Description
            .Should().Contain("damage for an attack").And.Contain("two hands").And.Contain("Two-Handed or Versatile");
        pack.Elements["srd521:epic-boon:dimensional-travel"].Entries.Single().Description
            .Should().Contain("unoccupied space you can see");
    }

    [TestMethod]
    public void SoldierAndSkilledToolCandidatesHaveSourceGroundedProficiencyEntries()
    {
        var pack = ReadPack();
        var tools = pack.Elements.Values.Where(element => element.Type == "tool").ToArray();
        tools.Should().HaveCount(37);
        pack.Elements.Values.Count(element => element.Property<ToolProficiencyProperty>() is not null).Should().Be(37);

        foreach (var tool in tools)
        {
            tool.Property<ToolProficiencyProperty>().Should().NotBeNull();
            tool.Rules.Should().BeEmpty();
            tool.Entries.Should().ContainSingle();
            var entry = tool.Entries.Single();
            entry.Id.Should().Be("tool");
            entry.Name.Should().Be($"{tool.Name} proficiency");
            entry.Description.Should().Contain("Proficiency Bonus").And.Contain("ability checks using this tool")
                .And.Contain("proficiency in a skill used with the check").And.Contain("Advantage");
        }

        var soldier = pack.Elements["srd521:background:soldier"];
        var gamingSet = soldier.Rules.Single(rule => rule.Id == "gaming-set");
        tools.Where(tool => ContentPack.Matches(gamingSet, tool)).Select(tool => tool.Id).Should().BeEquivalentTo(
            "srd521:gaming-set:dice", "srd521:gaming-set:dragonchess",
            "srd521:gaming-set:playing-cards", "srd521:gaming-set:three-dragon-ante");
        pack.Elements["srd521:soldier-package:a"].Property<PackageProperty>()!.Items
            .Should().ContainSingle(item =>
                item.TargetSelection == "srd521:character:default/background/srd521:background:soldier/gaming-set"
                && item.Quantity == 1);

        var skilled = pack.Elements["srd521:origin-feat:skilled"].Property<FeatDefinitionProperty>()!;
        var choice = skilled.Effects.OfType<FeatDefinitionProperty.ProficiencyChoice>().Single();
        choice.Count.Should().Be(3);
        choice.Types.Should().Equal("skill", "tool");
        tools.Should().OnlyContain(tool => choice.Types.Contains(tool.Type));
    }

    [TestMethod]
    public void SoldierGamingSetChoicesProjectTheirOwnProficiencyReminderInTheGenericEvaluator()
    {
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default");
        var rules = new BuildRules(ReadPack(), binding);
        var background = $"{binding.CharacterElementId}/background";
        var selection = $"{background}/srd521:background:soldier/gaming-set";
        string[] ids =
        [
            "srd521:gaming-set:dice", "srd521:gaming-set:dragonchess",
            "srd521:gaming-set:playing-cards", "srd521:gaming-set:three-dragon-ante"
        ];

        foreach (var id in ids)
        {
            var composition = rules.RecordChoice(rules.Initialize(binding), background, ["srd521:background:soldier"]);
            rules.View(composition).ToolProficiencies.Should().BeEmpty();
            composition = rules.RecordChoice(composition, selection, [id]);
            var entryName = $"{rules.Element(id).Name} proficiency";
            var view = rules.View(composition);
            var proficiency = view.ToolProficiencies.Should().ContainSingle().Subject;
            proficiency.ElementId.Should().Be(id);
            proficiency.Name.Should().Be(rules.Element(id).Name);
            proficiency.Sources.Should().Equal($"{selection}/{id}");
            view.Entries.Should().ContainSingle(entry =>
                entry.Name == entryName && entry.Description!.Contains("Proficiency Bonus", StringComparison.Ordinal));
            view.Entries.Should().ContainSingle(entry =>
                entry.Name == rules.Element(id).Name && entry.Description == "Tool proficiency");
        }
    }

    [TestMethod]
    public void MagicInitiateRemainsVisibleButCannotBeNewlySelectedAndRetainedStateIsNotSheetReady()
    {
        const string human = "srd521:species:human";
        const string magic = "srd521:origin-feat:magic-initiate";
        var binding = new CharacterContentBinding("srd-5.2.1-f05", "1.1.0", "srd521:character:default");
        var rules = new BuildRules(ReadPack(), binding);
        var species = $"{binding.CharacterElementId}/species";
        var choice = $"{species}/{human}/versatile";
        var composition = rules.RecordChoice(rules.Initialize(binding), species, [human]);
        var offered = rules.View(composition).Selections.Single(selection => selection.Id == choice);
        offered.CandidateResults.Should().ContainSingle(candidate => candidate.Element.Id == magic);
        Action select = () => rules.RecordChoice(composition, choice, [magic]);
        select.Should().Throw<CharacterDependencyUnavailableException>();
        BuildRules.Facts(composition).Choices.Should().NotContainKey(choice);
        rules.RecordChoice(composition, choice, ["srd521:origin-feat:alert"]);
        rules.RecordChoice(composition, choice, ["srd521:origin-feat:skilled"]);

        var dnd = (CharacterComposition)composition;
        var facts = BuildRules.Facts(composition);
        var retainedChoices = facts.Choices.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        retainedChoices[choice] = [magic];
        var retained = new CharacterComposition(dnd.Build, new BuildFacts(retainedChoices, facts.Inputs, facts.Receipts,
            facts.ArmorId, facts.WeaponId, facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, facts.Advancement));
        var view = rules.View(retained);
        view.SheetReady.Should().BeFalse();
        view.ReadinessIssues.Should().Contain(issue => issue.Code == "feat.dependencies-unavailable");
        BuildRules.Facts(retained).Choices[choice].Should().Equal(magic);
    }

    [TestMethod]
    public void SuccessorRetainsAllOldElementAndRuleIdsAndPublishedBytes()
    {
        var oldBytes = File.ReadAllBytes(ContentPath("srd-5.2.1-f05.json"));
        Convert.ToHexString(SHA256.HashData(oldBytes)).Should().Be(OldDigest);
        using var oldStream = new MemoryStream(oldBytes);
        var interpreter = new ContentPackInterpreter();
        var oldDocument = new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(oldStream);
        var oldPack = interpreter.Interpret(oldDocument);
        oldPack.Elements["srd521:gaming-set:dice"].Property<ToolProficiencyProperty>().Should().BeNull();
        var oldRoot = JsonNode.Parse(oldBytes)!.AsObject();
        var newRoot = JsonNode.Parse(File.ReadAllBytes(ContentPath(SuccessorFile)))!.AsObject();
        var newer = newRoot["elements"]!.AsArray().ToDictionary(
            element => element!["id"]!.GetValue<string>(), element => element!);

        foreach (var old in oldRoot["elements"]!.AsArray())
        {
            var id = old!["id"]!.GetValue<string>();
            newer.Should().ContainKey(id);
            var oldRuleIds = old["rules"]!.AsArray().Select(rule => rule!["id"]!.GetValue<string>());
            var newRuleIds = newer[id]["rules"]!.AsArray().Select(rule => rule!["id"]!.GetValue<string>());
            foreach (var oldRuleId in oldRuleIds)
            {
                newRuleIds.Should().Contain(oldRuleId);
            }
        }

        var oldFighter = oldRoot["elements"]!.AsArray().Single(element =>
            element!["id"]!.GetValue<string>() == "srd521:class:fighter")!;
        JsonNode.DeepEquals(oldFighter["properties"], newer["srd521:class:fighter"]["properties"]).Should().BeTrue();
    }

    private static ContentPack ReadPack()
    {
        using var stream = File.OpenRead(ContentPath(SuccessorFile));
        var interpreter = new ContentPackInterpreter();
        return interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
    }

    private static string ContentPath(string file)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, ContentDirectory, file);
            if (File.Exists(path))
            {
                return path;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("The assigned source content file was not found.", file);
    }
}

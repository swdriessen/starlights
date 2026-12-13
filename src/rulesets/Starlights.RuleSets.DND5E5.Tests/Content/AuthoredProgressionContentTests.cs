using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Progression;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Tests.Content;

[TestClass]
public sealed class AuthoredProgressionContentTests
{
    [TestMethod]
    public void Read_AuthoredFighterMasteryContent()
    {
        using var stream = typeof(ContentPack).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json");
        stream.Should().NotBeNull();
        using var text = new StreamReader(stream!);
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter]))
            .Read(text.ReadToEnd()));
        pack.Version.Should().Be("1.8.0");
        var mastery = pack.Elements["srd521:class:fighter"].Rules.OfType<SelectionContentRule>()
            .Single(rule => rule.Id == "weapon-masteries");
        mastery.CountByProgression.Should().NotBeNull();
        var choices = pack.Elements.Values.Where(candidate => ContentPack.Matches(mastery, candidate)).ToArray();
        choices.Should().HaveCount(9);
        choices.Select(choice => choice.Property<WeaponMasteryProperty>()!.WeaponId).Should().OnlyHaveUniqueItems();
        choices.Should().OnlyContain(choice => choice.Type == "mastery"
            && pack.Elements.ContainsKey(choice.Property<WeaponMasteryProperty>()!.WeaponId));
        choices.Where(choice => pack.Elements[choice.Property<WeaponMasteryProperty>()!.WeaponId]
                .Property<WeaponProfileProperty>() is not null)
            .Select(choice => choice.Property<WeaponMasteryProperty>()!.WeaponId)
            .Should().BeEquivalentTo("srd521:item:flail", "srd521:item:greatsword", "srd521:item:javelin");
        choices.Where(choice => pack.Elements[choice.Property<WeaponMasteryProperty>()!.WeaponId]
                .Property<WeaponProfileProperty>() is null)
            .Select(choice => choice.Property<WeaponMasteryProperty>()!.WeaponId)
            .Should().BeEquivalentTo("srd521:item:greataxe", "srd521:item:greatclub", "srd521:item:mace",
                "srd521:item:maul", "srd521:item:shortbow", "srd521:item:spear");
        var cleave = pack.Elements["srd521:mastery:greataxe"].Entries.Single().Description;
        cleave.Should().Contain("within your reach").And.Contain("5 feet of the first");
    }

    [TestMethod]
    [DataRow("duplicate-kind")]
    [DataRow("missing-weapon")]
    [DataRow("wrong-candidate-type")]
    public void Read_RejectsInvalidOrDuplicateMasteryKindMappings(string mutation)
    {
        // arrange
        using var stream = typeof(ContentPack).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json");
        stream.Should().NotBeNull();
        var document = JsonNode.Parse(stream!)!;
        var elements = document["elements"]!.AsArray();
        JsonNode Element(string id)
        {
            return elements.Single(item => item!["id"]!.GetValue<string>() == id)!;
        }
        var flailMapping = Element("srd521:mastery:flail")["properties"]!.AsArray()
            .Single(item => item!["kind"]!.GetValue<string>() == "weapon-mastery")!;
        flailMapping["weapon"]!.GetValue<string>().Should().Be("srd521:item:flail");
        Element("srd521:mastery:flail")["type"]!.GetValue<string>().Should().Be("mastery");
        switch (mutation)
        {
            case "duplicate-kind":
                flailMapping["weapon"] = "srd521:item:spear";
                flailMapping["weapon"]!.GetValue<string>().Should().Be("srd521:item:spear");
                break;
            case "missing-weapon":
                flailMapping["weapon"] = "srd521:item:missing";
                flailMapping["weapon"]!.GetValue<string>().Should().Be("srd521:item:missing");
                break;
            case "wrong-candidate-type":
                Element("srd521:mastery:flail")["type"] = "feature";
                Element("srd521:mastery:flail")["type"]!.GetValue<string>().Should().Be("feature");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(mutation));
        }
        var content = document.ToJsonString();
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));

        // act
        var interpret = () => interpreter.Interpret(reader.Read(content));

        // assert
        interpret.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void Read_AndInterpret_RegisteredProgressionAndGain()
    {
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var pack = interpreter.Interpret(reader.Read(_content));

        var progression = pack.Elements["test:class:umbra"].GetComponent<ProgressionComponent>();
        progression.Should().NotBeNull();
        progression!.Declaration.Key.Should().Be("class-level");
        progression.Declaration.Maximum.Should().Be(4);
        var gain = pack.Elements["test:feature:vitality"].Property<HitPointGainComponent>();
        gain.Should().NotBeNull();
        gain!.Modifier.Should().Be("intelligence.modifier");
        gain.ScopeKind.Should().Be("per-attained-level");
        gain.Target.Should().Be("hit-points");
    }

    [TestMethod]
    public void Read_RejectsMalformedGain()
    {
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var read = () => reader.Read(_content.Replace("\"die\":8", "\"die\":\"8\"", StringComparison.Ordinal));

        read.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void BuildTraversal_ReportsAnUnimplementedAppliedGain()
    {
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var pack = interpreter.Interpret(reader.Read(_content));
        var graph = new BuildOccurrenceGraph(pack,
            BuildEvaluationIntent.FromCompositionFacts(BuildFacts.Empty, []),
            null, _ => false, _ => false);

        graph.Apply("test:feature:vitality", "test:feature:vitality", 0);
        graph.UnsupportedMechanics.Should().ContainSingle()
            .Which.ElementId.Should().Be("test:feature:vitality");
    }

    [TestMethod]
    public void BuildTraversal_AnchorsTheRealSelectedClassAndItsActualGrant()
    {
        const string emptyRules = "\"rules\":[]";
        var index = _content.IndexOf(emptyRules, StringComparison.Ordinal);
        var content = _content.Remove(index, emptyRules.Length)
            .Insert(index, "\"rules\":[{\"id\":\"vitality\",\"kind\":\"grant\",\"target\":\"test:feature:vitality\"}]")
            .Replace("\"elements\":[", """
                "elements":[
                {"id":"test:character:one","name":"Character","type":"character","ruleset":"DND5E5",
                 "rules":[{"id":"class","kind":"selection","options":{"ids":["test:class:umbra"]}}]},
                """, StringComparison.Ordinal);
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var pack = interpreter.Interpret(reader.Read(content));
        var entryId = Guid.NewGuid();
        var facts = new BuildFacts(
            new Dictionary<string, IReadOnlyList<string>> { ["test:character:one/class"] = ["test:class:umbra"] },
            new Dictionary<string, int>(), [], null, null)
        {
            AuthoredAdvancement = new(1, [new(entryId, "test:class:umbra", "test:character:one/class", 1, true)], [])
        };
        var graph = new BuildOccurrenceGraph(pack, BuildEvaluationIntent.FromCompositionFacts(facts, []),
            null, _ => false, _ => false, facts.AuthoredAdvancement);
        graph.Apply("test:character:one", "test:character:one", 0);

        var occurrence = graph.OccurrenceKeys[
            "test:character:one/class/test:class:umbra/vitality"];
        occurrence.Kind.Should().Be(OccurrenceKind.Grant);
        occurrence.First.Should().Be("vitality");
        occurrence.Second.Should().Be("test:feature:vitality");
        occurrence.Parent!.Kind.Should().Be(OccurrenceKind.Entry);
        occurrence.Parent.First.Should().Be(entryId.ToString("D"));
        occurrence.Parent.Parent!.Kind.Should().Be(OccurrenceKind.SelectionAnswer);
        occurrence.Parent.Parent.Second.Should().Be("test:class:umbra");
        occurrence.Parent.Parent.Parent!.Kind.Should().Be(OccurrenceKind.Root);
        var binding = AuthoredHitPointBinding.TryCreate(pack,
            new CharacterContentBinding("test-pack", "1.0.0", "test:character:one"),
            graph, facts.AuthoredAdvancement, "test:character:one/class/test:class:umbra/vitality");
        binding.Should().NotBeNull();
        binding!.Origin.Should().Be(occurrence);
        binding.Content!.PackId.Should().Be("test-pack");
        binding.AuthoredMechanic!.Modifier.Should().Be("intelligence.modifier");
        AuthoredHitPointBinding.TryCreate(pack,
            new CharacterContentBinding("test-pack", "1.0.1", "test:character:one"),
            graph, facts.AuthoredAdvancement, "test:character:one/class/test:class:umbra/vitality")
            .Should().BeNull();
    }

    private const string _content = """
        {
          "format":"starlights-content/1",
          "id":"test-pack","version":"1.0.0","name":"Test","licence":"MIT",
          "attribution":"Original synthetic test content.",
          "elements":[
            {
              "id":"test:class:umbra","name":"Umbra","type":"class","ruleset":"DND5E5",
              "properties":{"progression":{"key":"class-level","minimum":1,"maximum":4}},
              "rules":[]
            },
            {
              "id":"test:feature:vitality","name":"Vitality","type":"feature","ruleset":"DND5E5",
              "properties":{"hitPointGain":{
                "mechanic":{"id":"DND5E5.hit-point-gain","version":1},
                "scope":{"kind":"per-attained-level","progression":"class-level","subject":"current-or-nearest"},
                "target":"hit-points","die":8,"fixed":5,
                "modifier":"intelligence.modifier","starting":"maximum-die"
              }},
              "rules":[]
            }
          ]
        }
        """;
}

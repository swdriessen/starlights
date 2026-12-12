using System.Text.Json;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Progression;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class NumericFeatDecisionFactsTests
{
    private const string _decision = """
        {"owner":{"rootElementId":"root","edges":[
        {"kind":"answer","ruleId":"class","elementId":"fighter"},
        {"kind":"entry","entryId":"11111111-1111-4111-8111-111111111111"},
        {"kind":"answer","ruleId":"feat-4","elementId":"asi"}]},
        "decisionId":"ability-increase","increases":[{"abilityId":"strength","amount":2}]}
        """;

    [TestMethod]
    public void StructuredOwnersRoundTripAndDistinguishTypedEdges()
    {
        // arrange
        var grant = _decision.Replace("\"kind\":\"answer\",\"ruleId\":\"feat-4\"",
            "\"kind\":\"grant\",\"ruleId\":\"feat-4\"", StringComparison.Ordinal);
        var json = "{\"version\":1,\"decisions\":[" + _decision + "," + grant + "]}";

        // act
        var facts = JsonSerializer.Deserialize<NumericFeatDecisionFacts>(json)!;
        var restored = JsonSerializer.Deserialize<NumericFeatDecisionFacts>(JsonSerializer.Serialize(facts))!;

        // assert
        restored.Decisions.Should().HaveCount(2);
        NumericFeatDecisionFacts.SameKey(restored.Decisions[0], restored.Decisions[1]).Should().BeFalse();
        restored.Decisions[0].Owner.Edges[1].EntryId.Should().Be(Guid.Parse("11111111-1111-4111-8111-111111111111"));
        restored.Decisions[0].Increases.Single().Amount.Should().Be(2);
    }

    [TestMethod]
    public void RejectsMalformedAndAmbiguousPersistedFacts()
    {
        // arrange
        var valid = "{\"version\":1,\"decisions\":[" + _decision + "]}";
        var invalid = new[]
        {
            "null",
            valid.Replace("\"version\":1", "\"version\":2", StringComparison.Ordinal),
            valid.Replace("\"version\":1", "\"version\":1,\"version\":1", StringComparison.Ordinal),
            valid.Replace("\"version\":1", "\"version\":1,\"extra\":true", StringComparison.Ordinal),
            valid.Replace("\"decisions\":[", "\"decisions\":null,\"unused\":[", StringComparison.Ordinal),
            "{\"version\":1,\"decisions\":[" + _decision + "," + _decision + "]}",
            valid.Replace("\"amount\":2", "\"amount\":2.5", StringComparison.Ordinal),
            valid.Replace("\"amount\":2", "\"amount\":null", StringComparison.Ordinal),
            valid.Replace("\"kind\":\"entry\"", "\"kind\":\"entry\",\"ruleId\":\"forged\"", StringComparison.Ordinal),
            valid.Replace("11111111-1111-4111-8111-111111111111", "00000000-0000-0000-0000-000000000000", StringComparison.Ordinal),
            valid.Replace("{\"abilityId\":\"strength\",\"amount\":2}",
                "{\"abilityId\":\"strength\",\"amount\":1},{\"abilityId\":\"strength\",\"amount\":1}", StringComparison.Ordinal)
        };

        // act and assert
        foreach (var json in invalid)
        {
            Action deserialize = () => JsonSerializer.Deserialize<NumericFeatDecisionFacts>(json);
            deserialize.Should().Throw<JsonException>();
        }
    }

    [TestMethod]
    public void EmptyPartRoundTripsWithoutInventingDecisions()
    {
        // arrange
        const string json = """{"version":1,"decisions":[]}""";

        // act
        var result = JsonSerializer.Deserialize<NumericFeatDecisionFacts>(json)!;

        // assert
        result.Decisions.Should().BeEmpty();
        JsonSerializer.Serialize(result).Should().Be(json);
    }

    [TestMethod]
    public void ProgrammaticConstructionRejectsMalformedAndDuplicateOwners()
    {
        // arrange
        var valid = JsonSerializer.Deserialize<NumericFeatDecisionFacts>(
            "{\"version\":1,\"decisions\":[" + _decision + "]}")!.Decisions.Single();
        var invalidEdge = valid with
        {
            Owner = valid.Owner with
            {
                Edges = [new("entry", "forged", null, Guid.NewGuid())]
            }
        };
        var invalidIncreases = valid with
        {
            Increases = [new("strength", 1), new("strength", 1)]
        };

        // act
        Action edge = () => _ = new NumericFeatDecisionFacts([invalidEdge]);
        Action duplicate = () => _ = new NumericFeatDecisionFacts([valid, valid]);
        Action increases = () => _ = new NumericFeatDecisionFacts([invalidIncreases]);

        // assert
        edge.Should().Throw<ArgumentException>();
        duplicate.Should().Throw<ArgumentException>();
        increases.Should().Throw<ArgumentException>();
    }

    [TestMethod]
    public void ProgrammaticConstructionCopiesMutableCollections()
    {
        // arrange
        var edges = new List<NumericFeatDecisionFacts.Edge> { new("answer", "class", "fighter", null) };
        var increases = new List<NumericFeatDecisionFacts.Increase> { new("strength", 2) };
        var decisions = new List<NumericFeatDecisionFacts.Decision>
        {
            new(new("root", edges), "ability-increase", increases)
        };

        // act
        var facts = new NumericFeatDecisionFacts(decisions);
        edges.Clear();
        increases.Clear();
        decisions.Clear();

        // assert
        facts.Decisions.Should().ContainSingle();
        facts.Decisions[0].Owner.Edges.Should().ContainSingle();
        facts.Decisions[0].Increases.Should().ContainSingle();
        JsonSerializer.Deserialize<NumericFeatDecisionFacts>(JsonSerializer.Serialize(facts))!
            .Decisions.Should().ContainSingle();
    }

    [TestMethod]
    public void CompositionRoundTripRequiresThePartOnlyOnTheConfiguredExactBinding()
    {
        // arrange
        var key = new CharacterCapabilityKey("DND5E5", "test-pack", "1.0.0", "root",
            "character-advancement", 2);
        var enabled = new Ruleset(new AuthoredCapabilityKeys([key], [key.Content]));
        var ordinary = new Ruleset(new AuthoredCapabilityKeys([key]));
        var initial = (CharacterComposition)enabled.Initialize(key.Content);
        var part = JsonSerializer.Deserialize<NumericFeatDecisionFacts>(
            "{\"version\":1,\"decisions\":[" + _decision + "]}")!;
        var composition = new CharacterComposition(initial.Build, initial.Facts! with { FeatAbilityDecisions = part });
        var json = JsonSerializer.Serialize(composition);

        // act
        var restored = (CharacterComposition)enabled.DeserializePersistedComposition(json);
        var withoutPart = JsonNode.Parse(json)!;
        withoutPart["Facts"]!.AsObject().Remove("FeatAbilityDecisions");
        var missing = enabled.DeserializePersistedComposition(withoutPart.ToJsonString());

        // assert
        restored.Facts!.FeatAbilityDecisions!.Decisions.Should().ContainSingle();
        enabled.Invoking(policy => policy.Validate(key.Content, restored)).Should().NotThrow();
        enabled.Invoking(policy => policy.Validate(key.Content, missing))
            .Should().Throw<InvalidSavedBuildCompositionException>();
        ordinary.Invoking(policy => policy.Validate(key.Content, restored))
            .Should().Throw<InvalidSavedBuildCompositionException>();
        Action explicitNull = () => enabled.DeserializePersistedComposition(
            json.Replace("\"FeatAbilityDecisions\":{", "\"FeatAbilityDecisions\":null,\"rejected\":{",
                StringComparison.Ordinal));
        explicitNull.Should().Throw<JsonException>();
    }

    [TestMethod]
    public void GenericEditsPreserveRetainedNumericDecisionFacts()
    {
        // arrange - test-only numeric binding; the production pin is not yet registered.
        const string root = "srd521:character:authored-fighter";
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json")!;
        var pack = interpreter.Interpret(reader.Read(stream));
        var key = new CharacterCapabilityKey("DND5E5", pack.PackId, pack.Version, root, "character-advancement", 2);
        var policy = new Ruleset(new AuthoredCapabilityKeys([key], [key.Content], [key.Content]));
        var rules = new BuildRules(pack, key.Content, policy);
        var initial = (CharacterComposition)rules.Initialize(key.Content);
        var part = JsonSerializer.Deserialize<NumericFeatDecisionFacts>(
            "{\"version\":1,\"decisions\":[" + _decision + "]}")!;
        var composition = new CharacterComposition(initial.Build, initial.Facts! with { FeatAbilityDecisions = part });

        // act
        var restricted = rules.SetSourceRestrictions(composition, ["source:srd-5.2.1"]);
        var physical = rules.ChangeAbilityGeneration(restricted, "physical-dice", false);
        var assigned = rules.AssignAbilities(physical, new Dictionary<string, int>
        {
            ["strength"] = 15, ["dexterity"] = 13, ["constitution"] = 14,
            ["intelligence"] = 12, ["wisdom"] = 10, ["charisma"] = 8
        });

        // assert
        foreach (var result in new[] { restricted, physical, assigned })
        {
            BuildRules.Facts(result).FeatAbilityDecisions.Should().BeSameAs(part);
        }
    }

    [TestMethod]
    public void NumericOwnerCapturePreservesEntryAndTypedProvenance()
    {
        // arrange
        var root = OccurrenceKey.Root("root");
        var selectedClass = OccurrenceKey.Answer(root, "class", "fighter");
        var id = Guid.NewGuid();
        var entry = OccurrenceKey.Entry(selectedClass, id.ToString("D"));
        var grant = OccurrenceKey.Grant(entry, "feature", "feature-id");
        var feat = OccurrenceKey.Answer(grant, "feat", "asi");
        var keys = new HashSet<OccurrenceKey> { root, selectedClass, entry, grant, feat };
        var provenance = new Dictionary<OccurrenceKey, BuildOccurrenceGraph.EdgeKind?>
        {
            [grant] = BuildOccurrenceGraph.EdgeKind.Grant
        };

        // act
        var owner = BuildOccurrenceGraph.CaptureNumericOwner(feat, "root", keys, provenance);

        // assert
        owner.RootElementId.Should().Be("root");
        owner.Edges.Select(edge => edge.Kind).Should().Equal("answer", "entry", "grant", "answer");
        owner.Edges[1].EntryId.Should().Be(id);
        provenance[grant] = null;
        Action ambiguous = () => BuildOccurrenceGraph.CaptureNumericOwner(feat, "root", keys, provenance);
        ambiguous.Should().Throw<InvalidOperationException>();
        keys.Remove(entry);
        provenance[grant] = BuildOccurrenceGraph.EdgeKind.Grant;
        Action missing = () => BuildOccurrenceGraph.CaptureNumericOwner(feat, "root", keys, provenance);
        missing.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void RetainedNumericOwnerMustMatchClassEvidenceAndFeatDeclaration()
    {
        // arrange - modify an in-memory fixture, never the trusted embedded pack.
        const string root = "srd521:character:authored-fighter";
        const string fighter = "srd521:class:fighter";
        const string asi = "srd521:general-feat:ability-score-improvement";
        const string strength = "srd521:ability:strength";
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json")!;
        var source = JsonNode.Parse(stream)!;
        var feat = source["elements"]!.AsArray().Single(element => (string?)element!["id"] == asi)!;
        feat["properties"] = JsonNode.Parse("""
            [{"kind":"feat-definition","category":"general","repeatability":{"kind":"repeatable"},
              "prerequisite":{"kind":"character-level","minimum":4},
              "abilityIncrease":{"id":"ability-increase","maximum":20,
                "abilityIds":["srd521:ability:strength"],
                "options":[{"count":1,"amount":2}]},
              "benefitsComplete":true,"effects":[]}]
            """);
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        var pack = interpreter.Interpret(reader.Read(source.ToJsonString()));
        var content = new CharacterContentBinding(pack.PackId, pack.Version, root);
        var id = Guid.NewGuid();
        var entry = new AuthoredClassEntry(id, fighter, root + "/class", 4, true)
        {
            OwnerEvidence = AuthoredOwnerEvidence.Captured(new(root, [], "class"))
        };
        var advancement = new AuthoredAdvancementFacts(2, [entry], []);
        var owner = new NumericFeatDecisionFacts.Owner(root,
        [
            new("answer", "class", fighter, null),
            new("entry", null, null, id),
            new("answer", "feat-4", asi, null)
        ]);
        var decision = new NumericFeatDecisionFacts.Decision(owner, "ability-increase", [new(strength, 2)]);
        var valid = new NumericFeatDecisionFacts([decision]);
        var forged = new NumericFeatDecisionFacts([decision with
        {
            Owner = owner with
            {
                Edges = [owner.Edges[0], new("entry", null, null, Guid.NewGuid()), owner.Edges[2]]
            }
        }]);
        var wrongAmount = new NumericFeatDecisionFacts([decision with { Increases = [new(strength, 1)] }]);
        var noEntry = new NumericFeatDecisionFacts([decision with
        {
            Owner = owner with { Edges = [owner.Edges[0], owner.Edges[2]] }
        }]);

        // act and assert
        Action validate = () => NumericFeatOwnerValidation.Validate(pack, content, advancement, valid);
        Action forgedEntry = () => NumericFeatOwnerValidation.Validate(pack, content, advancement, forged);
        Action forgedAmount = () => NumericFeatOwnerValidation.Validate(pack, content, advancement, wrongAmount);
        Action missingEntry = () => NumericFeatOwnerValidation.Validate(pack, content, advancement, noEntry);
        validate.Should().NotThrow();
        forgedEntry.Should().Throw<InvalidSavedBuildCompositionException>();
        forgedAmount.Should().Throw<InvalidSavedBuildCompositionException>();
        missingEntry.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void NumericContributionsClipAndAttributeSameLevelOriginsDeterministically()
    {
        // arrange
        NumericFeatAbilityCalculation.Increase[] items =
        [
            new(4, "owner-b", "b", "strength", 2, 20),
            new(4, "owner-a", "a", "strength", 2, 20)
        ];

        // act
        var result = NumericFeatAbilityCalculation.Calculate("strength", 19, items);
        var reversed = NumericFeatAbilityCalculation.Calculate("strength", 19, items.Reverse().ToArray());
        var missing = NumericFeatAbilityCalculation.Calculate("strength", null, items);
        var capped = NumericFeatAbilityCalculation.Calculate("strength", 20, items);

        // assert
        result.Score.Should().Be(20);
        result.Contributions.Select(item => item.SourceOccurrenceId).Should().Equal("a", "b");
        result.Contributions.Select(item => item.Applied).Should().Equal(1, 0);
        result.Contributions.Select(item => item.Suppressed).Should().Equal(1, 2);
        reversed.Contributions.Should().Equal(result.Contributions);
        missing.Score.Should().BeNull();
        missing.Contributions.Should().OnlyContain(item => item.Applied == null && item.Suppressed == null);
        capped.Contributions.Should().OnlyContain(item => item.Applied == 0 && item.Suppressed == 2);
    }
}

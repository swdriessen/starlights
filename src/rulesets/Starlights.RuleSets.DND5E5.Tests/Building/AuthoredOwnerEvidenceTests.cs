using AwesomeAssertions;
using System.Text.Json;
using System.Text.Json.Nodes;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.RuleSets.DND5E5.Tests.Building;

[TestClass]
public sealed class AuthoredOwnerEvidenceTests
{
    [TestMethod]
    public void V2Structure_RequiresEvidenceAndExactLegacyGainBinding()
    {
        // arrange
        var entryId = Guid.NewGuid();
        var path = new AuthoredOwnerPath("test:root", [], "class");
        var baseline = AuthoredOwnerEvidence.LegacyBaseline(path, "hp", "test:hp");
        var entry = new AuthoredClassEntry(entryId, "test:class", "test:selection", 1, true)
            { OwnerEvidence = baseline };
        var gain = new AuthoredHitPointGain(Guid.NewGuid(), entryId, "hp", "test:hp", 1,
            "automatic-starting", null, null, "pending", null, null);
        var valid = new AuthoredAdvancementFacts(2, [entry], [gain]);
        var missing = new AuthoredAdvancementFacts(2, [entry with { OwnerEvidence = null }], [gain]);
        var forged = new AuthoredAdvancementFacts(2,
            [entry with { OwnerEvidence = AuthoredOwnerEvidence.LegacyBaseline(path, "other", "test:hp") }], [gain]);

        // act
        Action validStructure = valid.ValidateV2Structure;
        Action missingEvidence = missing.ValidateV2Structure;
        Action forgedBinding = forged.ValidateV2Structure;
        Action normalEntry = valid.ValidateStructure;

        // assert
        validStructure.Should().NotThrow();
        missingEvidence.Should().Throw<InvalidSavedBuildCompositionException>();
        forgedBinding.Should().Throw<InvalidSavedBuildCompositionException>();
        normalEntry.Should().NotThrow();
    }

    [TestMethod]
    public void OwnerPath_CopiesEdgesAndRejectsDepthBeyondGraphLimit()
    {
        // arrange
        var edges = new List<AuthoredOwnerEdge> { new("grant", "g", "child") };
        var path = new AuthoredOwnerPath("root", edges, "class");
        edges.Clear();
        var tooDeep = Enumerable.Range(1, 31)
            .Select(index => new AuthoredOwnerEdge("grant", $"g{index}", $"child{index}")).ToArray();

        // act
        Action invalid = () => new AuthoredOwnerPath("root", tooDeep, "class");

        // assert
        path.Edges.Should().ContainSingle();
        invalid.Should().Throw<ArgumentException>();
    }

    [TestMethod]
    public void PersistedEvidence_PreservesV1AndStructurallyReadsV2()
    {
        // arrange
        var entryId = Guid.NewGuid();
        var entry = new AuthoredClassEntry(entryId, "test:class", "test:selection", 1, true);
        var gain = new AuthoredHitPointGain(Guid.NewGuid(), entryId, "hp", "test:hp", 1,
            "automatic-starting", null, null, "pending", null, null);
        var composition = new CharacterComposition(new BuildPart("awaiting-choices"),
            new BuildFacts(new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<string, int>(),
                [], null, null) { AuthoredAdvancement = new(1, [entry], [gain]) });
        var json = JsonSerializer.Serialize(composition);
        var withNull = JsonNode.Parse(json)!;
        withNull["Facts"]!["AuthoredAdvancement"]!["Entries"]![0]!["ownerEvidence"] = null;
        var path = new AuthoredOwnerPath("test:root", [], "class");
        var v2 = new CharacterComposition(composition.Build, composition.Facts! with
        {
            AuthoredAdvancement = new(2, [entry with { OwnerEvidence = AuthoredOwnerEvidence.Captured(path) }], [gain])
        });

        // act
        var policy = new Ruleset();
        var roundTrip = (CharacterComposition)policy.DeserializePersistedComposition(json);
        var entryJson = JsonSerializer.Serialize(entry with { OwnerEvidence = AuthoredOwnerEvidence.Captured(path) });
        var evidenceRoundTrip = JsonSerializer.Deserialize<AuthoredClassEntry>(entryJson)!;
        var injected = JsonNode.Parse(json)!;
        injected["Facts"]!["AuthoredAdvancement"]!["Entries"]![0]!["ownerEvidence"] =
            JsonNode.Parse(entryJson)!["ownerEvidence"]!.DeepClone();
        Action readNull = () => policy.DeserializePersistedComposition(withNull.ToJsonString());
        Action readInjected = () => policy.DeserializePersistedComposition(injected.ToJsonString());
        Action readV2 = () => policy.DeserializePersistedComposition(JsonSerializer.Serialize(v2));

        // assert
        json.Should().NotContain("ownerEvidence");
        roundTrip.Facts!.AuthoredAdvancement!.Entries.Single().Should().Be(entry);
        entryJson.Should().Contain("ownerEvidence");
        evidenceRoundTrip.OwnerEvidence!.Path.SamePath(path).Should().BeTrue();
        readNull.Should().Throw<JsonException>();
        readInjected.Should().Throw<JsonException>();
        readV2.Should().NotThrow();
        Action unconfigured = () => policy.Validate(v2);
        unconfigured.Should().Throw<InvalidSavedBuildCompositionException>();
    }

    [TestMethod]
    public void StrictEvidence_RoundTripsCapturedAndLegacyWithoutPromotion()
    {
        // arrange
        var path = new AuthoredOwnerPath("test:root",
            [new("option", "x", "test:owner"), new("answer", "branch", "test:child")], "class");
        var captured = AuthoredOwnerEvidence.Captured(path);
        var baseline = AuthoredOwnerEvidence.LegacyBaseline(path, "hp", "test:hp");

        // act
        var capturedJson = JsonSerializer.Serialize(captured);
        var baselineJson = JsonSerializer.Serialize(baseline);
        var capturedAgain = JsonSerializer.Deserialize<AuthoredOwnerEvidence>(capturedJson)!;
        var baselineAgain = JsonSerializer.Deserialize<AuthoredOwnerEvidence>(baselineJson)!;

        // assert
        capturedAgain.Kind.Should().Be("captured-selection");
        baselineAgain.Kind.Should().Be("legacy-validation-baseline");
        capturedAgain.Path.SamePath(path).Should().BeTrue();
        baselineAgain.Path.SamePath(path).Should().BeTrue();
        baselineAgain.GrantId.Should().Be("hp");
        baselineAgain.GrantTargetElementId.Should().Be("test:hp");
        capturedJson.Should().NotContain("grantId");
    }

    [TestMethod]
    [DataRow("""{"kind":"captured-selection","version":1,"rootElementId":"r","edges":[],"decisionRuleId":"d","extra":0}""")]
    [DataRow("""{"kind":"captured-selection","kind":"legacy-validation-baseline","version":1,"rootElementId":"r","edges":[],"decisionRuleId":"d"}""")]
    [DataRow("""{"kind":"captured-selection","version":2,"rootElementId":"r","edges":[],"decisionRuleId":"d"}""")]
    [DataRow("""{"kind":"captured-selection","version":1,"rootElementId":"r","edges":null,"decisionRuleId":"d"}""")]
    [DataRow("""{"kind":"legacy-validation-baseline","version":1,"rootElementId":"r","edges":[],"decisionRuleId":"d","grantId":"g"}""")]
    [DataRow("""{"kind":"captured-selection","version":1,"rootElementId":"r","edges":[],"decisionRuleId":"d","grantId":null}""")]
    [DataRow("""{"kind":"captured-selection","version":1,"rootElementId":"r","edges":[{"kind":"grant","ruleId":"g","targetElementId":"x","extra":1}],"decisionRuleId":"d"}""")]
    [DataRow("""{"kind":"captured-selection","version":1,"rootElementId":"r","edges":[{"kind":"option","offerId":"x","targetElementId":"r"}],"decisionRuleId":"d"}""")]
    [DataRow("""{"kind":"captured-selection","version":1,"rootElementId":"r","edges":[{"kind":"answer","selectionRuleId":"a","selectionRuleId":"b","answerElementId":"x"}],"decisionRuleId":"d"}""")]
    [DataRow("""{"kind":"captured-selection","version":1,"rootElementId":"r","edges":[{"kind":"entry","ruleId":"e","targetElementId":"x"}],"decisionRuleId":"d"}""")]
    [DataRow("""{"kind":"unknown","version":1,"rootElementId":"r","edges":[],"decisionRuleId":"d"}""")]
    public void StrictEvidence_RejectsMalformedJson(string json)
    {
        // act
        Action read = () => JsonSerializer.Deserialize<AuthoredOwnerEvidence>(json);

        // assert
        read.Should().Throw<JsonException>();
    }
}

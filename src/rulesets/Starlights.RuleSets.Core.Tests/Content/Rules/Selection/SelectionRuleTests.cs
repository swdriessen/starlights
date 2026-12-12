using AwesomeAssertions;
using Starlights.RuleSets.Core.Content.Rules;
using Starlights.RuleSets.Core.Content.Rules.Selection;
using Starlights.RuleSets.Core.Progression;

namespace Starlights.RuleSets.Core.Tests.Content.Rules.Selection;

[TestClass]
public sealed class SelectionRuleTests
{
    private const string _progressionCount = """
        {"subject":"current-or-nearest","progression":"class-level","thresholds":[
          {"atLeast":1,"count":3},{"atLeast":4,"count":4},
          {"atLeast":10,"count":5},{"atLeast":16,"count":6}]}
        """;

    [TestMethod]
    [DataRow(1, 3)]
    [DataRow(3, 3)]
    [DataRow(4, 4)]
    [DataRow(9, 4)]
    [DataRow(10, 5)]
    [DataRow(15, 5)]
    [DataRow(16, 6)]
    [DataRow(20, 6)]
    public void ProgressionCount_UsesNearestEstablishedOwnerAndHighestThreshold(int level, int expected)
    {
        // arrange
        var rule = RuleTestContent.ReadRule<SelectionRuleDefinition>(
            $$"""{"id":"pick","kind":"selection","options":{"type":"feature"},"countByProgression":{{_progressionCount}}}""");
        var root = OccurrenceKey.Root("root");
        var owner = OccurrenceKey.Grant(root, "first", "owner");
        var leaf = OccurrenceKey.Grant(owner, "nested", "feature");
        var other = OccurrenceKey.Grant(root, "other", "other");
        var declaration = new ProgressionDeclaration("class-level", 1, 20);
        var keys = new HashSet<OccurrenceKey> { root, owner, leaf, other };

        // act
        var result = rule.CountByProgression!.Resolve(leaf, keys,
            [new(root, declaration, 20), new(owner, declaration, level), new(other, declaration, 20)]);

        // assert
        result.Count.Should().Be(expected);
        result.Reason.Should().BeNull();
    }

    [TestMethod]
    public void ProgressionCount_DoesNotFallbackForMissingAmbiguousOrBelowThreshold()
    {
        // arrange
        var rule = RuleTestContent.ReadRule<SelectionRuleDefinition>(
            $$"""{"id":"pick","kind":"selection","options":{"type":"feature"},"countByProgression":{{_progressionCount}}}""");
        var root = OccurrenceKey.Root("root");
        var owner = OccurrenceKey.Grant(root, "first", "owner");
        var keys = new HashSet<OccurrenceKey> { root, owner };
        var declaration = new ProgressionDeclaration("class-level", 0, 20);

        // act
        var missing = rule.CountByProgression!.Resolve(owner, keys, [new(root, declaration, 4), new(owner, declaration, null)]);
        var ambiguous = rule.CountByProgression.Resolve(owner, keys,
            [new(root, declaration, 4), new(owner, declaration, 1), new(owner, declaration, 2)]);
        var below = rule.CountByProgression.Resolve(owner, keys, [new(owner, declaration, 0)]);

        // assert
        missing.Should().Be(new ProgressionSelectionCountResult(null, ProgressionSelectionCountReason.MissingProgression));
        ambiguous.Should().Be(new ProgressionSelectionCountResult(null, ProgressionSelectionCountReason.InvalidProgression));
        below.Should().Be(new ProgressionSelectionCountResult(null, ProgressionSelectionCountReason.NoApplicableThreshold));
    }

    [TestMethod]
    [DataRow("""{"subject":"current-or-nearest","progression":"x","thresholds":[]}""")]
    [DataRow("""{"subject":"character","progression":"x","thresholds":[{"atLeast":1,"count":1}]}""")]
    [DataRow("""{"subject":"current-or-nearest","progression":" ","thresholds":[{"atLeast":1,"count":1}]}""")]
    [DataRow("""{"subject":"current-or-nearest","progression":"x","thresholds":[{"atLeast":1,"count":0}]}""")]
    [DataRow("""{"subject":"current-or-nearest","progression":"x","thresholds":[{"atLeast":0,"count":1}]}""")]
    [DataRow("""{"subject":"current-or-nearest","progression":"x","thresholds":[{"atLeast":1,"count":"3"}]}""")]
    [DataRow("""{"subject":"current-or-nearest","progression":"x","thresholds":[{"atLeast":1,"count":1},{"atLeast":1,"count":2}]}""")]
    [DataRow("""{"subject":"current-or-nearest","progression":"x","thresholds":[{"atLeast":2,"count":1},{"atLeast":1,"count":2}]}""")]
    [DataRow("""{"subject":"current-or-nearest","progression":"x","thresholds":[{"atLeast":1,"count":1,"extra":true}]}""")]
    [DataRow("""{"subject":"current-or-nearest","progression":"x","thresholds":[{"atLeast":1,"count":1}],"extra":true}""")]
    public void ProgressionCount_RejectsInvalidDeclarations(string declaration)
    {
        // arrange
        var json = $$"""{"id":"pick","kind":"selection","options":{"type":"feature"},"countByProgression":{{declaration}}}""";

        // act
        var read = () => RuleTestContent.ReadRule<SelectionRuleDefinition>(json);

        // assert
        read.Should().Throw<ContentRuleReadException>();
    }

    [TestMethod]
    public void ProgressionCount_RejectsDuplicatePropertiesAtContentBoundary()
    {
        // arrange
        const string json = """
            {"id":"pick","kind":"selection","options":{"type":"feature"},"countByProgression":
             {"subject":"current-or-nearest","progression":"x","thresholds":[{"atLeast":1,"count":1,"count":2}]}}
            """;

        // act
        var read = () => RuleTestContent.ReadRule<SelectionRuleDefinition>(json);

        // assert
        read.Should().Throw<System.Text.Json.JsonException>();
    }

    [TestMethod]
    public void ProgressionCount_RejectsExplicitFixedCount()
    {
        // arrange
        var json = $$"""{"id":"pick","kind":"selection","options":{"type":"feature"},"count":1,"countByProgression":{{_progressionCount}}}""";

        // act
        var read = () => RuleTestContent.ReadRule<SelectionRuleDefinition>(json);

        // assert
        read.Should().Throw<ContentRuleReadException>();
    }

    [TestMethod]
    public void Read_LoadsTheTypedSelectionByTypeFromDemoElementJson()
    {
        // arrange
        const string json = """{"id":"training","kind":"selection","options":{"type":"training"},"count":2}""";

        // act
        var rule = RuleTestContent.ReadRule<SelectionRuleDefinition>(json);

        // assert
        rule.Should().BeEquivalentTo(new SelectionRuleDefinition("training", "training", [], 2));
    }

    [TestMethod]
    public void Read_DefaultsOmittedCountWithoutImposingARulesetMaximum()
    {
        // arrange
        const string omitted = """{"id":"training","kind":"selection","options":{"type":"training"}}""";
        const string explicitCount = """{"id":"training","kind":"selection","options":{"type":"training"},"count":21}""";

        // act
        var defaultRule = RuleTestContent.ReadRule<SelectionRuleDefinition>(omitted);
        var countedRule = RuleTestContent.ReadRule<SelectionRuleDefinition>(explicitCount);

        // assert
        defaultRule.Count.Should().Be(1);
        countedRule.Count.Should().Be(21);
    }

    [TestMethod]
    public void Read_PreservesExactIdentitySelectorsAndTheirDeclarationOrder()
    {
        // arrange
        const string json = """
            {"id":"training","kind":"selection",
             "options":{"ids":["demo:training:B","demo:training:a","demo:training:a"]}}
            """;

        // act
        var rule = RuleTestContent.ReadRule<SelectionRuleDefinition>(json);

        // assert
        rule.OptionIds.Should().Equal("demo:training:B", "demo:training:a", "demo:training:a");
        rule.OptionType.Should().BeNull();
    }

    [TestMethod]
    public void Read_RetainsAnUninterpretedRequirement()
    {
        // arrange
        const string json = """
            {"id":"training","kind":"selection","options":{"type":"training"},
             "requirement":{"subject":"example","fact":"ready","is":true}}
            """;

        // act
        var rule = RuleTestContent.ReadRule<SelectionRuleDefinition>(json);

        // assert
        rule.Requirement!.Value.GetProperty("subject").GetString().Should().Be("example");
    }

    [TestMethod]
    [DataRow("""{}""")]
    [DataRow("""{"ids":[]}""")]
    [DataRow("""{"type":"training","ids":["demo:training:a"]}""")]
    [DataRow("""{"ids":[null]}""")]
    [DataRow("""{"ids":[" "]}""")]
    [DataRow("""{"tag":null}""")]
    [DataRow("""{"tag":" "}""")]
    [DataRow("""{"type":3}""")]
    [DataRow("""{"all":[]}""")]
    [DataRow("""{"any":{}}""")]
    [DataRow("""{"not":[]}""")]
    [DataRow("""{"type":"training","tag":"x"}""")]
    [DataRow("""{"type":"training","unknown":true}""")]
    public void Read_RejectsMissingAmbiguousOrInvalidSelectors(string options)
    {
        // arrange
        var element = RuleTestContent.ReadElement(
            $$"""[{"id":"training","kind":"selection","options":{{options}}}]""");
        var reader = new ContentRuleReaders();

        // act
        var read = () => reader.Read(element);

        // assert
        read.Should().Throw<ContentRuleReadException>();
    }

    [TestMethod]
    public void Read_CombinesNestedPredicatesWithExactMatching()
    {
        // arrange
        const string json = """
            {"id":"pick","kind":"selection","options":{"any":[
              {"all":[{"type":"subclass"},{"tag":"fighter"},{"not":{"tag":"excluded"}}]},
              {"ids":["demo:other","demo:other"]}]}}
            """;

        // act
        var expression = RuleTestContent.ReadRule<SelectionRuleDefinition>(json).Expression;

        // assert
        expression.Matches("demo:a", "subclass", ["fighter"]).Should().BeTrue();
        expression.Matches("demo:a", "subclass", ["Fighter"]).Should().BeFalse();
        expression.Matches("demo:a", "subclass", ["fighter", "excluded"]).Should().BeFalse();
        expression.Matches("demo:other", "feature", []).Should().BeTrue();
        expression.ExplicitIds.Should().Equal("demo:other", "demo:other");
    }

    [TestMethod]
    public void Read_RejectsExpressionsBeyondTheDepthLimit()
    {
        // arrange
        var expression = """{"tag":"x"}""";
        for (var index = 0; index < 32; index++)
        {
            expression = $$"""{"not":{{expression}}}""";
        }

        // act
        var read = () => RuleTestContent.ReadRule<SelectionRuleDefinition>(
            $$"""{"id":"pick","kind":"selection","options":{{expression}}}""");

        // assert
        read.Should().Throw<ContentRuleReadException>();
    }

    [TestMethod]
    public void GeneratedEmptyIdentitySetMatchesNothingButEmptyLegacySelectorFails()
    {
        // arrange
        var generated = SelectionExpression.FromGeneratedIds([]);

        // act
        var legacy = () => SelectionExpression.FromLegacy(null, []);

        // assert
        generated.Matches("demo:a", "feature", []).Should().BeFalse();
        legacy.Should().Throw<ContentRuleReadException>();
    }

    [TestMethod]
    public void Copy_UsesChangedLegacySelectorsWithoutChangingTheOriginalOrUnmodifiedCompoundPredicate()
    {
        // arrange
        var typeRule = RuleTestContent.ReadRule<SelectionRuleDefinition>(
            """{"id":"type","kind":"selection","options":{"type":"first"}}""");
        var idsRule = RuleTestContent.ReadRule<SelectionRuleDefinition>(
            """{"id":"ids","kind":"selection","options":{"ids":["demo:first"]}}""");
        var compoundRule = RuleTestContent.ReadRule<SelectionRuleDefinition>(
            """{"id":"compound","kind":"selection","options":{"not":{"tag":"excluded"}}}""");

        // act
        var changedType = typeRule with { OptionType = "second" };
        var changedIds = idsRule with { OptionIds = ["demo:second"] };
        var unchangedCompound = compoundRule with { Count = 2 };
        var changedCompound = compoundRule with { OptionType = "second" };

        // assert
        typeRule.Expression.Matches("demo:first", "first", []).Should().BeTrue();
        changedType.Expression.Matches("demo:first", "second", []).Should().BeTrue();
        changedType.Expression.Matches("demo:first", "first", []).Should().BeFalse();
        idsRule.Expression.Matches("demo:first", "feature", []).Should().BeTrue();
        changedIds.Expression.ExplicitIds.Should().Equal("demo:second");
        changedIds.Expression.Matches("demo:second", "feature", []).Should().BeTrue();
        unchangedCompound.Expression.Matches("demo:first", "feature", ["excluded"]).Should().BeFalse();
        changedCompound.Expression.Matches("demo:first", "second", ["excluded"]).Should().BeTrue();
    }
}

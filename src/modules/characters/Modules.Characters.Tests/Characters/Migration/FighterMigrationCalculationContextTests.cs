using System.Collections.Immutable;
using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Building.Migration;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters.Migration;

[TestClass]
public sealed class FighterMigrationCalculationContextTests
{
    private static readonly FighterMigrationArtifacts _artifacts = FighterMigrationArtifacts.Verify(
        Bytes("srd-5.2.1-reference.json"), Bytes("srd-5.2.1-f05-1.3.0.json"));

    [TestMethod]
    [DataRow(14, false, 14, 2)]
    [DataRow(12, true, 14, 2)]
    [DataRow(14, true, 16, 3)]
    public void ActualTargetEvaluation_IncludesEffectiveBackgroundIncreases_WithoutHpAuthority(
        int input, bool increase, int score, int modifier)
    {
        var prepared = Prepare(input, increase);
        var context = FighterMigrationCalculationContext.Create(_artifacts, prepared);

        context.Evaluation.RawInput.Should().Be(input);
        context.Evaluation.Score.Should().Be(score);
        context.Evaluation.Modifier.Should().Be(modifier);
        context.Evaluation.Eligible.Should().BeTrue();
        context.Evaluation.CharacterLevel.Should().Be(1);
        context.Evaluation.UnresolvedDependencies.Should().BeEmpty();
        context.Evaluation.ContributingSources.Should().Contain(source => source.EndsWith("/input/standard-array", StringComparison.Ordinal));
        if (increase)
        {
            context.Evaluation.ContributingSources.Should().Contain(source => source.Contains("soldier-increases:con-str", StringComparison.Ordinal));
        }
        var snapshot = new BuildRules(_artifacts.Target, FighterMigrationArtifacts.TargetBinding)
            .EvaluateInitialMigration(prepared, context.Root);
        snapshot.Statistics.Single(statistic => statistic.Id == "hit-points").Value.Should().BeNull();
        typeof(FighterMigrationCalculationContext).GetProperties(
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .Should().NotContain(property => property.PropertyType == typeof(FighterMigrationBaseline)
                || property.PropertyType == typeof(FighterAdvancementFacts)
                || typeof(ICharacterComposition).IsAssignableFrom(property.PropertyType));
    }

    [TestMethod]
    public void MissingInput_FallbackZeroIsNotAValidEvaluation()
    {
        var context = FighterMigrationCalculationContext.Create(_artifacts, Prepare(null, false));

        context.Evaluation.InputState.Should().Be("absent");
        context.Evaluation.RawInput.Should().BeNull();
        context.Evaluation.IsFallback.Should().BeTrue();
        context.Evaluation.Score.Should().BeNull();
        context.Evaluation.Modifier.Should().BeNull();
        context.Evaluation.Eligible.Should().BeFalse();
    }

    [TestMethod]
    public void SourceExcludedRoot_RetainsEntryWithoutActiveLevelOrHp()
    {
        var prepared = Prepare(14, false, inactive: true);
        var context = FighterMigrationCalculationContext.Create(_artifacts, prepared);
        var view = new BuildRules(_artifacts.Target, FighterMigrationArtifacts.TargetBinding)
            .EvaluateInitialMigration(prepared, context.Root);

        context.Root.Entry.ClassLevel.Should().Be(1);
        context.Root.Entry.Active.Should().BeFalse();
        context.Evaluation.RootReasonCodes.Should().Equal("candidate.source-excluded");
        context.Evaluation.CharacterLevel.Should().BeNull();
        context.Evaluation.Eligible.Should().BeFalse();
        view.Occurrences.Should().NotContain(occurrence => occurrence.Element.Id == FighterMigrationArtifacts.Fighter);
        view.Statistics.Should().NotContain(statistic => statistic.Id == "hit-points");
    }

    [TestMethod]
    public void CalculationOnlyTypes_RejectReadAndWrite()
    {
        var prepared = Prepare(14, false);
        var context = FighterMigrationCalculationContext.Create(_artifacts, prepared);

        Action writeContext = () => JsonSerializer.Serialize(context);
        Action readContext = () => JsonSerializer.Deserialize<FighterMigrationCalculationContext>("{}");
        Action writeIntent = () => JsonSerializer.Serialize(prepared);
        Action readIntent = () => JsonSerializer.Deserialize<PreparedFighterMigrationIntent>("{}");
        writeContext.Should().Throw<JsonException>();
        readContext.Should().Throw<JsonException>();
        writeIntent.Should().Throw<JsonException>();
        readIntent.Should().Throw<JsonException>();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ActualArtifactDigest_IsVerifiedBeforeInterpretation(bool target)
    {
        var sourceBytes = Bytes("srd-5.2.1-reference.json");
        var targetBytes = Bytes("srd-5.2.1-f05-1.3.0.json");
        var altered = (target ? targetBytes : sourceBytes).Add((byte)' ');
        Action verify = () => FighterMigrationArtifacts.Verify(target ? sourceBytes : altered, target ? altered : targetBytes);

        verify.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void AbsentAndEmptyMastery_PreparationPreservesDistinctionAndCopiesInput()
    {
        var choices = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [FighterMigrationArtifacts.Root + "/class"] = new[] { FighterMigrationArtifacts.Fighter }
        };
        var inputs = new Dictionary<string, int> { ["constitution"] = 14 };
        var facts = new BuildFacts(choices, inputs, [], null, null);
        var absent = FighterMigrationFactMapper.PrepareKnownSourceIntent(facts, FighterMigrationIdentity.ForCharacter(Guid.NewGuid()).EntryId);
        choices[FighterMigrationArtifacts.Root + "/class/" + FighterMigrationArtifacts.Fighter + "/masteries"] = [];
        var empty = FighterMigrationFactMapper.PrepareKnownSourceIntent(new(choices, inputs, [], null, null),
            FighterMigrationIdentity.ForCharacter(Guid.NewGuid()).EntryId);
        inputs["constitution"] = 12;

        absent.ClassChoices.Should().BeEmpty();
        empty.ClassChoices.Single().Answers.Should().BeEmpty();
        absent.Inputs["constitution"].Should().Be(14);
        empty.Inputs["constitution"].Should().Be(14);
        FighterMigrationCalculationContext.Create(_artifacts, absent).Evaluation.Eligible.Should().BeTrue();
        FighterMigrationCalculationContext.Create(_artifacts, empty).Evaluation.Eligible.Should().BeTrue();
    }

    private static PreparedFighterMigrationIntent Prepare(int? constitution, bool increase, bool inactive = false)
    {
        var choices = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [FighterMigrationArtifacts.Root + "/class"] = new[] { FighterMigrationArtifacts.Fighter }
        };
        if (increase)
        {
            choices[FighterMigrationArtifacts.Root + "/background"] = ["srd521:background:soldier"];
            choices[FighterMigrationArtifacts.Root + "/background/srd521:background:soldier/ability-increases"] =
                ["srd521:soldier-increases:con-str"];
        }
        var facts = new BuildFacts(choices, constitution.HasValue
            ? new Dictionary<string, int> { ["constitution"] = constitution.Value } : new Dictionary<string, int>(),
            [], null, null, sourceIds: inactive ? [] : null);
        var character = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var classified = FighterSourceClassifier.Classify(owner, character,
            new(owner, character, SourceClassOrigin.CompositionOnly), FighterMigrationArtifacts.SourceBinding,
            _artifacts.SourceDocument, JsonSerializer.Serialize(new CharacterComposition(new("awaiting-choices"), facts)),
            FighterSourceClassifier.PolicyVersion, "DND5E5");
        classified.Disposition.Should().Be(FighterSourceDisposition.WriterCompatible);
        return FighterMigrationFactMapper.PrepareKnownSourceIntent(classified.Facts!,
            FighterMigrationIdentity.ForCharacter(character).EntryId);
    }

    private static ImmutableArray<byte> Bytes(string file)
    {
        using var source = typeof(Ruleset).Assembly.GetManifestResourceStream($"Starlights.RuleSets.DND5E5.Content.{file}")!;
        using var bytes = new MemoryStream();
        source.CopyTo(bytes);
        return ImmutableArray.CreateRange(bytes.ToArray());
    }
}

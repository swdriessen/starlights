using System.Text.Json;
using System.Globalization;
using AwesomeAssertions;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Building.Migration;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters.Migration;

/// <summary>
/// Documents real verified-pair reachability, not an indeterminate-evaluation substitute.
/// Inactivity makes HP pending but does not make the retained raw Constitution unknown.
/// </summary>
[TestClass]
public sealed class FighterMigrationConstitutionReachabilityTests
{
    [TestMethod]
    public void VerifiedArtifacts_ConstitutionScoreDependenciesAreRawInputAndFiniteLiteralOrdinaryEffects()
    {
        var artifacts = FighterMigrationPlannerTests.Artifacts;
        var sourceAbility = artifacts.Source.Elements["srd521:ability:constitution"].Property<AbilityProperty>()!;
        var targetAbility = artifacts.Target.Elements["srd521:ability:constitution"].Property<AbilityProperty>()!;
        targetAbility.Modifier.Should().Be(sourceAbility.Modifier);
        targetAbility.Maximum.Should().Be(sourceAbility.Maximum);
        targetAbility.Prefix.Should().Be("constitution");
        string[] owners = ["srd521:soldier-increases:all", "srd521:soldier-increases:con-dex",
            "srd521:soldier-increases:con-str", "srd521:soldier-increases:dex-con", "srd521:soldier-increases:str-con"];
        foreach (var pack in new[] { artifacts.Source, artifacts.Target })
        {
            var effects = pack.Elements.Values.Where(element => element.Rules.Any(rule =>
                rule.Kind == "statistic" && rule.Target == "constitution.score")).ToArray();
            effects.Select(element => element.Id).Order(StringComparer.Ordinal).Should().Equal(owners);
            effects.SelectMany(element => element.Rules.Where(rule => rule.Target == "constitution.score"))
                .Select(rule => int.Parse(rule.Value!, CultureInfo.InvariantCulture))
                .Should().OnlyContain(value => value == 1 || value == 2);
            pack.Elements[FighterMigrationArtifacts.Root].Rules.Should().ContainSingle(rule =>
                rule.Kind == "grant" && rule.Target == "srd521:ability:constitution" && rule.Requirement == null);
            pack.Elements.Values.Where(element => element.Type == "mastery")
                .Should().OnlyContain(element => element.Property<FeatDefinitionProperty>() == null);
        }
        // Initial migration excludes general class feats/ASI, so their later runtime
        // unresolved-capability mechanism is not an initial level-1 dependency.
    }

    [TestMethod]
    [DataRow(3, false)]
    [DataRow(14, false)]
    [DataRow(18, false)]
    [DataRow(3, true)]
    [DataRow(14, true)]
    [DataRow(18, true)]
    public async Task EveryDeclaredOrdinaryConstitutionEffect_WithPresentValidInput_RemainsDeterminate(
        int input, bool sourceExcluded)
    {
        var artifacts = FighterMigrationPlannerTests.Artifacts;
        var sourceRules = new BuildRules(artifacts.Source, FighterMigrationArtifacts.SourceBinding);
        var targetRules = new BuildRules(artifacts.Target, FighterMigrationArtifacts.TargetBinding);
        var registration = FighterMigrationRegistration.CreateVerified(
            FighterMigrationPlannerTests.SourceBytes, FighterMigrationPlannerTests.TargetBytes);
        string?[] effects = [null, "str-con", "dex-con", "con-str", "con-dex", "all"];
        foreach (var effect in effects)
        {
            var context = FighterMigrationPlannerTests.Context(null, sourceExcluded);
            var source = new Ruleset().DeserializePersistedComposition(context.Source.Composition);
            // Genuine production operations, generation validation and source decoder.
            source = sourceRules.ChangeAbilityGeneration(source, "physical-dice", false);
            source = sourceRules.AssignAbilities(source, new Dictionary<string, int> { ["constitution"] = input });
            if (effect is not null)
            {
                // Set choices while offered, then restore the exact retained exclusion.
                source = sourceRules.SetSourceRestrictions(source, [FighterMigrationArtifacts.SourceId]);
                source = sourceRules.RecordChoice(source, FighterMigrationArtifacts.Root + "/background", ["srd521:background:soldier"]);
                source = sourceRules.RecordChoice(source,
                    FighterMigrationArtifacts.Root + "/background/srd521:background:soldier/ability-increases",
                    ["srd521:soldier-increases:" + effect]);
                if (sourceExcluded)
                {
                    source = sourceRules.SetSourceRestrictions(source, []);
                }
            }
            var json = JsonSerializer.Serialize(source, source.GetType());
            source = new Ruleset().DeserializePersistedComposition(json);
            sourceRules.Validate(source);
            var sourceEvaluation = ConstitutionInputEvaluation.Evaluate(BuildRules.Facts(source).Inputs, sourceRules.View(source), []);
            sourceEvaluation.State.Should().Be("valid", "the source input is actual, present and contract-valid");
            sourceEvaluation.IsFallback.Should().BeFalse();
            context = context with { Source = context.Source with { Composition = json } };

            var plan = await registration.Planner.PlanAsync(context, FighterMigrationPlannerTests.SourceBytes,
                FighterMigrationPlannerTests.TargetBytes, CancellationToken.None);

            plan.Composition.Should().NotBeNull("verified ordinary effect {0} must be representable", effect ?? "none");
            var decoded = new Ruleset().DeserializePersistedComposition(JsonSerializer.Serialize(plan.Composition, plan.Composition!.GetType()));
            targetRules.Validate(decoded);
            var targetEvaluation = ConstitutionInputEvaluation.Evaluate(BuildRules.Facts(decoded).Inputs, targetRules.View(decoded),
                FighterMigrationCandidateBuilder.Provider(artifacts).UnresolvedConstitutionDependencies(BuildRules.Facts(decoded)));
            targetEvaluation.State.Should().Be("valid");
            targetEvaluation.IsFallback.Should().BeFalse();
            targetEvaluation.Dependencies.Should().BeEmpty();
            targetEvaluation.Score.Should().Be(sourceEvaluation.Score);
            targetEvaluation.Modifier.Should().Be(sourceEvaluation.Modifier);
            var baseline = BuildRules.Facts(decoded).Advancement!.MigrationBaseline!;
            baseline.PendingReasonsAtApproval.Should().NotContain(FighterMigrationPendingReason.EffectiveConstitutionUndetermined);
            if (sourceExcluded)
            {
                baseline.PendingReasonsAtApproval.Should().Equal(FighterMigrationPendingReason.FighterContextUnavailable);
            }
        }
    }
}

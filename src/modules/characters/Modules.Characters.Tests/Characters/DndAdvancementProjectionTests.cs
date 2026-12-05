using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class DndAdvancementProjectionTests
{
    [TestMethod]
    [DataRow("1.0.0")]
    [DataRow("1.1.0")]
    public void CompletionMarkerAllowsOnlyTheActualInitialExceptionOrCurrentReadyRevision(string version)
    {
        var (character, rules, provider) = Fixture(version);
        var view = rules.View(character.Build!.Composition);
        var initial = new CharacterEditState(character, 0, "ready", null, null, null, null);
        DndAdvancementProjection.Project(initial, rules, view, provider).CharacterLevel.Should().BeNull();
        Action invalidInitial = () => DndAdvancementProjection.Project(initial with { OperationId = Guid.NewGuid() }, rules, view, provider);
        invalidInitial.Should().Throw<CharacterCapabilityEditConflictException>()
            .Which.Code.Should().Be("character.calculation-unavailable");
        Action missingMarker = () => DndAdvancementProjection.Project(initial with { Revision = 2 }, rules, view, provider);
        missingMarker.Should().Throw<CharacterCapabilityEditConflictException>()
            .Which.Code.Should().Be("character.calculation-unavailable");
        Action staleMarker = () => DndAdvancementProjection.Project(initial with { Revision = 2, SheetRevision = 1 }, rules, view, provider);
        staleMarker.Should().Throw<CharacterCapabilityEditConflictException>()
            .Which.Code.Should().Be("character.calculation-unavailable");
        DndAdvancementProjection.Project(initial with { Revision = 2, SheetRevision = 2 }, rules, view, provider)
            .CharacterLevel.Should().BeNull();
        character.RecordChoice(rules, "srd521:character:default/class", ["srd521:class:fighter"], TestEditAcceptance.Candidate, provider);
        var changed = initial with { Character = character };
        Action notEmpty = () => DndAdvancementProjection.Project(changed, rules, rules.View(character.Build!.Composition), provider);
        notEmpty.Should().Throw<CharacterCapabilityEditConflictException>()
            .Which.Code.Should().Be("character.calculation-unavailable");
    }

    [TestMethod]
    public void ProjectionRejectsAnExactPinMismatchRatherThanUsingAnotherProvider()
    {
        var (character, rules, _) = Fixture("1.0.0");
        var (_, _, successor) = Fixture("1.1.0");
        var state = new CharacterEditState(character, 0, "ready", null, null, null, null);
        Action project = () => DndAdvancementProjection.Project(
            state, rules, rules.View(character.Build!.Composition), successor);
        project.Should().Throw<CharacterCapabilityEditConflictException>()
            .Which.Code.Should().Be("character.content-unavailable");
    }

    [TestMethod]
    public void QualifiedAsiWithoutNumericIntentKeepsCurrentConstitutionAndRestores()
    {
        var (character, rules, provider) = Fixture("1.1.0");
        character.ChangeAbilityGeneration(rules, "physical-dice", false, TestEditAcceptance.Candidate, provider);
        character.AssignAbilityScores(rules, new Dictionary<string, int> { ["constitution"] = 14 }, TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, "srd521:character:default/class", ["srd521:class:fighter"], TestEditAcceptance.Candidate, provider);
        var entry = Guid.Parse(BuildRules.Facts(character.Build!.Composition).Advancement!.Entries.Single().EntryId);
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry, 4,
            Enumerable.Range(2, 3).Select(level => new FighterAdvancementLifecycle.FixedGainIntent(
                level, FighterAdvancementFacts.HitPointGainMethod.Fixed)).ToArray()), TestEditAcceptance.Candidate, provider);
        var original = (CharacterComposition)character.Build!.Composition;
        var facts = BuildRules.Facts(original);
        var advancement = facts.Advancement!;
        var retained = new FighterAdvancementFacts(2, advancement.Entries,
            [new(entry.ToString("D"), ["srd521:class:fighter", "class-level:4"], "advancement",
                ["srd521:general-feat:ability-score-improvement"])], advancement.HitPointGains, []);
        var changed = new CharacterComposition(original.Build,
            new BuildFacts(facts.Choices, facts.Inputs, facts.Receipts, facts.ArmorId, facts.WeaponId,
                facts.AbilityGeneration, facts.OptionOverrides, facts.SourceIds, retained));
        var projected = Character.Create(Guid.NewGuid(), "Retained intent", new CharacterBuild(rules, rules.Content, changed));
        var response = Snapshot(projected, rules, provider, "ready");
        response.Gains.Should().OnlyContain(gain => gain.CurrentConstitutionModifier == 2
            && gain.CurrentAdjustment == 0 && gain.CurrentContribution != null);
        var partial = Partial(projected, rules, provider, "ready");
        var hp = partial.Statistics!.Single(stat => stat.SemanticRole == DndPartialResults.SemanticRole.MaximumHitPoints);
        hp.State.Should().Be(DndPartialResults.ResultState.Resolved);
        hp.Value.Should().Be(36);
        partial.Statistics!.Single(stat => stat.SemanticRole == DndPartialResults.SemanticRole.CharacterLevel)
            .Value.Should().Be(4);
        partial.Entries!.Should().Contain(entry => entry.Name == "Action Surge"
            && entry.State == DndPartialResults.ResultState.Resolved);
        projected.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry, 3, []), TestEditAcceptance.Candidate, provider);
        var reduced = Snapshot(projected, rules, provider, "ready");
        reduced.Gains.Where(gain => gain.Activity == DndAdvancementResponse.GainActivity.Active)
            .Should().OnlyContain(gain => gain.CurrentConstitutionModifier == 2 && gain.CurrentContribution != null);
        reduced.Gains.Single(gain => gain.ClassLevel == 4).CurrentContribution.Should().BeNull();
        Partial(projected, rules, provider, "ready").Statistics!
            .Single(stat => stat.Id == "proficiency-bonus").State.Should().Be(DndPartialResults.ResultState.Resolved);
        projected.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry, 4, []), TestEditAcceptance.Candidate, provider);
        Snapshot(projected, rules, provider, "ready").Gains
            .Should().OnlyContain(gain => gain.CurrentConstitutionModifier == 2 && gain.CurrentContribution != null);
    }

    [TestMethod]
    public void PartialResultsUseCurrentProcessingAndIndependentLevelAndHitPoints()
    {
        var (character, rules, provider) = Fixture("1.1.0");
        character.ChangeAbilityGeneration(rules, "physical-dice", false, TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, "srd521:character:default/class", ["srd521:class:fighter"], TestEditAcceptance.Candidate, provider);
        var entry = Guid.Parse(BuildRules.Facts(character.Build!.Composition).Advancement!.Entries.Single().EntryId);
        character.ApplyCompositionEdit(rules, provider,
            new FighterLevelCommand(entry, 2, [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed)]), TestEditAcceptance.Candidate, provider);
        var unresolved = Partial(character, rules, provider, "ready");
        unresolved.CalculationRevision.Should().Be(3);
        unresolved.CalculationStatus.Should().Be(DndPartialResults.ProcessingStatus.Ready);
        unresolved.Statistics!.Single(item => item.SemanticRole == DndPartialResults.SemanticRole.CharacterLevel)
            .Value.Should().Be(2);
        var hp = unresolved.Statistics!.Single(item => item.SemanticRole == DndPartialResults.SemanticRole.MaximumHitPoints);
        hp.Value.Should().BeNull();
        hp.State.Should().Be(DndPartialResults.ResultState.Unresolved);
        hp.Issues.Should().NotBeEmpty();
        unresolved.Entries!.Should().Contain(item => item.Name == "Action Surge"
            && item.State == DndPartialResults.ResultState.Resolved);
        foreach (var status in new[] { "pending", "failed" })
        {
            var notReady = Partial(character, rules, provider, status);
            notReady.Statistics.Should().BeNull();
            notReady.Entries.Should().BeNull();
            using var json = JsonDocument.Parse(JsonSerializer.Serialize(notReady, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            json.RootElement.GetProperty("calculationStatus").GetString().Should().Be(status);
            json.RootElement.GetProperty("statistics").ValueKind.Should().Be(JsonValueKind.Null);
            json.RootElement.GetProperty("entries").ValueKind.Should().Be(JsonValueKind.Null);
        }

        character.AssignAbilityScores(rules, new Dictionary<string, int> { ["constitution"] = 14 }, TestEditAcceptance.Candidate, provider);
        var ready = Partial(character, rules, provider, "ready");
        var resolved = ready.Statistics!.Single(item => item.SemanticRole == DndPartialResults.SemanticRole.MaximumHitPoints);
        resolved.State.Should().Be(DndPartialResults.ResultState.Resolved);
        resolved.Value.Should().Be(20);
        resolved.Issues.Should().BeEmpty();
        resolved.Sources.Should().HaveCount(2);
        using var wire = JsonDocument.Parse(JsonSerializer.Serialize(ready, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        var wireHp = wire.RootElement.GetProperty("statistics").EnumerateArray()
            .Single(item => item.GetProperty("semanticRole").ValueKind == JsonValueKind.String
                && item.GetProperty("semanticRole").GetString() == "maximum-hit-points");
        wireHp.GetProperty("state").GetString().Should().Be("resolved");
        wireHp.GetProperty("unit").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [TestMethod]
    public void HistoricalHigherLevelProjectionDoesNotReuseLevelOneDependentValues()
    {
        var (character, rules, provider) = Fixture("1.0.0");
        character.ChangeAbilityGeneration(rules, "physical-dice", false, TestEditAcceptance.Candidate, provider);
        character.AssignAbilityScores(rules, new Dictionary<string, int> { ["constitution"] = 14 }, TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, "srd521:character:default/class", ["srd521:class:fighter"], TestEditAcceptance.Candidate, provider);
        var entry = Guid.Parse(BuildRules.Facts(character.Build!.Composition).Advancement!.Entries.Single().EntryId);
        character.ApplyCompositionEdit(rules, provider,
            new FighterLevelCommand(entry, 2, [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed)]), TestEditAcceptance.Candidate, provider);
        var partial = Partial(character, rules, provider, "ready");
        partial.Statistics!.Single(stat => stat.SemanticRole == DndPartialResults.SemanticRole.CharacterLevel)
            .Value.Should().Be(2);
        var hp = partial.Statistics!.Single(stat => stat.SemanticRole == DndPartialResults.SemanticRole.MaximumHitPoints);
        hp.Value.Should().Be(20);
        hp.Sources.Should().Equal(BuildRules.Facts(character.Build!.Composition).Advancement!.HitPointGains
            .Select(gain => gain.GainId));
        partial.Statistics!.Single(stat => stat.Id == "proficiency-bonus").State
            .Should().Be(DndPartialResults.ResultState.Unresolved);
    }

    [TestMethod]
    [DataRow("1.0.0")]
    [DataRow("1.1.0")]
    public void GainHistoryUsesCurrentSnapshotAndHidesPendingOrDormantCalculations(string version)
    {
        var (character, rules, provider) = Fixture(version);
        var initial = Snapshot(character, rules, provider, "ready");
        initial.CharacterLevel.Should().BeNull();
        initial.Entries.Should().BeEmpty();
        initial.Gains.Should().BeEmpty();

        character.ChangeAbilityGeneration(rules, "physical-dice", false, TestEditAcceptance.Candidate, provider);
        character.AssignAbilityScores(rules, new Dictionary<string, int> { ["constitution"] = 14 }, TestEditAcceptance.Candidate, provider);
        character.RecordChoice(rules, "srd521:character:default/class", ["srd521:class:fighter"], TestEditAcceptance.Candidate, provider);
        var levelOne = Snapshot(character, rules, provider, "ready");
        var entry = levelOne.Entries.Should().ContainSingle().Subject;
        entry.IsPrimary.Should().BeTrue();
        levelOne.CharacterLevel.Should().Be(1);
        var starting = levelOne.Gains.Should().ContainSingle().Subject;
        starting.ConstitutionModifierAtGain.Should().Be(2);
        starting.AcceptedBase.Should().Be(12);
        starting.CurrentConstitutionModifier.Should().Be(2);
        starting.CurrentAdjustment.Should().Be(0);
        starting.CurrentContribution.Should().Be(12);

        var pending = Snapshot(character, rules, provider, "pending").Gains.Single();
        pending.ConstitutionModifierAtGain.Should().Be(2);
        pending.AcceptedBase.Should().Be(12);
        pending.CurrentConstitutionModifier.Should().BeNull();
        pending.CurrentAdjustment.Should().BeNull();
        pending.CurrentContribution.Should().BeNull();
        pending.Issues.Should().ContainSingle(issue => issue.Code == "operation.pending");
        var failed = Snapshot(character, rules, provider, "failed").Gains.Single();
        failed.CurrentContribution.Should().BeNull();
        failed.Issues.Should().ContainSingle(issue => issue.Code == "operation.failed");

        character.ApplyCompositionEdit(rules, provider,
            new FighterLevelCommand(entry.EntryId, 2,
                [new(2, FighterAdvancementFacts.HitPointGainMethod.Fixed)]), TestEditAcceptance.Candidate, provider);
        var advanced = Snapshot(character, rules, provider, "ready");
        advanced.CharacterLevel.Should().Be(2);
        advanced.Gains.Should().HaveCount(2);
        var gainIds = advanced.Gains.Select(gain => gain.GainId).ToArray();
        advanced.Gains.Select(gain => gain.CurrentContribution).Should().Equal(12, 8);

        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry.EntryId, 1, []), TestEditAcceptance.Candidate, provider);
        var reduced = Snapshot(character, rules, provider, "ready");
        reduced.Gains.Select(gain => gain.GainId).Should().Equal(gainIds);
        reduced.Gains[1].Activity.Should().Be(DndAdvancementResponse.GainActivity.Dormant);
        reduced.Gains[1].CurrentConstitutionModifier.Should().BeNull();
        reduced.Gains[1].CurrentAdjustment.Should().BeNull();
        reduced.Gains[1].CurrentContribution.Should().BeNull();
        character.ApplyCompositionEdit(rules, provider, new FighterLevelCommand(entry.EntryId, 2, []), TestEditAcceptance.Candidate, provider);
        Snapshot(character, rules, provider, "ready").Gains.Select(gain => gain.GainId).Should().Equal(gainIds);
    }

    private static DndAdvancementResponse Snapshot(Character character, BuildRules rules,
        CharacterAdvancementCapabilityProvider provider, string status)
    {
        var state = new CharacterEditState(character, 3, status, Guid.NewGuid(), null, null, status == "ready" ? 3 : null);
        return DndAdvancementProjection.Project(state, rules, rules.View(character.Build!.Composition), provider);
    }

    private static DndPartialResults Partial(Character character, BuildRules rules,
        CharacterAdvancementCapabilityProvider provider, string status)
    {
        var state = new CharacterEditState(character, 3, status, Guid.NewGuid(), null, null, status == "ready" ? 3 : null);
        return DndPartialProjection.Project(state, rules, rules.View(character.Build!.Composition), provider);
    }

    private static (Character Character, BuildRules Rules, CharacterAdvancementCapabilityProvider Provider) Fixture(string version)
    {
        var resource = version == "1.0.0" ? "srd-5.2.1-f05.json" : "srd-5.2.1-f05-1.1.0.json";
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            $"Starlights.RuleSets.DND5E5.Content.{resource}")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var binding = new CharacterContentBinding("srd-5.2.1-f05", version, "srd521:character:default");
        var key = new CharacterCapabilityKey("DND5E5", binding.PackId, binding.PackVersion,
            binding.CharacterElementId, "character-advancement", 1);
        var provider = new CharacterAdvancementCapabilityProvider(key, pack.RawPackSha256,
            pack.Elements["srd521:class:fighter"].Property<FighterAdvancementProperty>()!, pack);
        var rules = new BuildRules(pack, binding);
        var character = Character.Create(Guid.NewGuid(), "Fighter",
            new CharacterBuild(rules, binding, rules.Initialize(binding)));
        return (character, rules, provider);
    }
}

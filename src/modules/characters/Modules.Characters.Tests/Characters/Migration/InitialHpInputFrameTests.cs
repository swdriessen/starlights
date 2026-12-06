using System.Globalization;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Starlights.RuleSets.DND5E5.Abilities;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Building.Migration;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters.Migration;

[TestClass]
public sealed class InitialHpInputFrameTests
{
    [TestMethod]
    public void InitialFrame_HasLiteralNonCircularUtf8Grammar_AndEqualsStrictCompletedProjection()
    {
        const string expected = """{"Domain":"starlights:us04:hp-evaluation:v1","Source":{"RulesetId":"DND5E5","PackId":"srd-5.2.1","PackVersion":"0.2.0","CharacterElementId":"srd521:character:default","RawPackSha256":"D31736058749597DBFB94BD9D7EFFDC56D19E8E56BC002E1E7450A0AA934518C"},"Target":{"RulesetId":"DND5E5","PackId":"srd-5.2.1-f05","PackVersion":"1.3.0","CharacterElementId":"srd521:character:default","RawPackSha256":"5ABCD0A39402AFCF3E96C0F7F76EFB89BCA254D7D9F87F594DA951BB91259E59"},"PolicyVersion":"current-app-0.2.0-fighter-source-v1","SchemaVersion":1,"CharacterId":"12345678-1234-1234-1234-1234567890ab","OwnerId":"11111111-1111-1111-1111-111111111111","OperationId":"22222222-2222-2222-2222-222222222222","ExpectedSourceRevision":6,"TentativeTargetRevision":7,"SourceStateSha256":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","OriginalSourceSet":"defaulted","Stage":"awaiting-choices","Intent":{"Choices":{"srd521:character:default/class":["srd521:class:fighter"]},"Inputs":{"constitution":14},"Receipts":[],"ArmorId":null,"WeaponId":null,"AbilityGeneration":{"Method":"standard-array","Rolls":[]},"OptionOverrides":{},"SelectedSourceIds":["source:srd-5.2.1"],"Entries":[{"EntryId":"a0074c85-cbfe-5739-a3a4-d50ff9c7117c","ClassElementId":"srd521:class:fighter","GrantOccurrence":"srd521:character:default/class","Order":0,"ClassLevel":1,"Active":true}],"ClassChoices":[],"AbilityIncreases":[],"WieldIntents":[]}}""";
        var context = FighterMigrationPlannerTests.Context(14);
        var candidate = FighterMigrationPlannerTests.Candidate(context);
        var bytes = InitialHpInputFrameV1.Encode(context, candidate.Calculation.Intent);

        bytes.Should().Equal(Encoding.UTF8.GetBytes(expected));
        InitialHpInputFrameV1.EncodeCompleted(context, candidate.Calculation.Intent.OriginalSourceSet,
            BuildRules.Facts(candidate.Composition)).Should().Equal(bytes);
        InitialHpInputFrameV1.Hash(bytes).Should().Be(candidate.InputHash);
        expected.Should().NotContain("MigrationBaseline").And.NotContain("Resolution").And.NotContain("HitPointGains");
    }

    [TestMethod]
    public void InitialFrame_IsIndependentOfMapInsertionOrderCultureAndEnclosingSerializerOptions()
    {
        var context = FighterMigrationPlannerTests.Context(14, mastery: 2);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(context.Source.Composition));
        var choices = facts.Choices.Concat(new[]
        {
            new KeyValuePair<string, IReadOnlyList<string>>(FighterMigrationArtifacts.Root + "/background", ["srd521:background:soldier"]),
            new KeyValuePair<string, IReadOnlyList<string>>(FighterMigrationArtifacts.Root + "/background/srd521:background:soldier/ability-increases",
                ["srd521:soldier-increases:con-str"])
        }).ToArray();
        var inputs = new Dictionary<string, int> { ["strength"] = 15, ["constitution"] = 14 };
        var (entry, _) = FighterMigrationIdentity.ForCharacter(context.Source.CharacterId);
        PreparedFighterMigrationIntent Prepare(bool reverse)
        {
            return FighterMigrationFactMapper.PrepareKnownSourceIntent(
                new BuildFacts((reverse ? choices.Reverse() : choices).ToDictionary(pair => pair.Key, pair => pair.Value),
                    (reverse ? inputs.Reverse() : inputs).ToDictionary(pair => pair.Key, pair => pair.Value), [], null, null), entry);
        }
        var before = InitialHpInputFrameV1.Encode(context, Prepare(false));
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            JsonSerializer.Serialize(facts, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true });
            InitialHpInputFrameV1.Encode(context, Prepare(true)).Should().Equal(before);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    [TestMethod]
    public void InitialFrame_PreservesOrderedDecisionsDiceAndOriginalSourcePresence()
    {
        var context = FighterMigrationPlannerTests.Context(14, mastery: 2);
        var facts = BuildRules.Facts(new Ruleset().DeserializePersistedComposition(context.Source.Composition));
        var (entry, _) = FighterMigrationIdentity.ForCharacter(context.Source.CharacterId);
        var original = FighterMigrationFactMapper.PrepareKnownSourceIntent(facts, entry);
        var first = InitialHpInputFrameV1.Encode(context, original);
        var choices = facts.Choices.ToDictionary(pair => pair.Key, pair => pair.Value);
        var mastery = FighterMigrationArtifacts.Root + "/class/" + FighterMigrationArtifacts.Fighter + "/masteries";
        choices[mastery] = choices[mastery].Reverse().ToArray();
        var reordered = FighterMigrationFactMapper.PrepareKnownSourceIntent(new(choices, facts.Inputs, [], null, null), entry);
        InitialHpInputFrameV1.Hash(InitialHpInputFrameV1.Encode(context, reordered)).Should().NotBe(InitialHpInputFrameV1.Hash(first));
        var explicitSource = FighterMigrationFactMapper.PrepareKnownSourceIntent(
            new(facts.Choices, facts.Inputs, [], null, null, sourceIds: [FighterMigrationArtifacts.SourceId]), entry);
        InitialHpInputFrameV1.Hash(InitialHpInputFrameV1.Encode(context, explicitSource)).Should().NotBe(InitialHpInputFrameV1.Hash(first));
        var history = new AbilityGeneration("physical-dice",
            Enumerable.Range(0, 6).Select(_ => new AbilityRoll([6, 5, 4, 1])).ToArray());
        var retained = FighterMigrationFactMapper.PrepareKnownSourceIntent(
            new(facts.Choices, facts.Inputs, [], null, null, abilityGeneration: history), entry);
        var bytes = InitialHpInputFrameV1.Encode(context, retained);
        Encoding.UTF8.GetString(bytes).Should().Contain("\"Dice\":[6,5,4,1]").And.NotContain("\"Total\"");
        InitialHpInputFrameV1.Hash(bytes).Should().NotBe(InitialHpInputFrameV1.Hash(first));
    }
}

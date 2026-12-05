using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Building.Migration;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.Modules.Characters.Tests.Characters.Migration;

/// <summary>
/// Pins the legacy pending-resolution preimages before the planner evaluation refactor.
/// </summary>
[TestClass]
public sealed class FighterLaterResolutionHashTests(TestContext testContext)
{
    private const string _root = "srd521:character:default";
    private const string _fighter = "srd521:class:fighter";
    private const string _source = "source:srd-5.2.1";
    private static readonly Guid _character = Guid.Parse("12345678-1234-1234-1234-1234567890ab");
    private static readonly Guid _owner = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid _approval = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid _input = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid _restore = Guid.Parse("44444444-4444-4444-4444-444444444444");
    // Literal UTF-8 golden vectors captured from the unmodified af76c921 runtime.
    private const string _golden01 = """{"Content":{"PackId":"srd-5.2.1-f05","PackVersion":"1.3.0","CharacterElementId":"srd521:character:default"},"Facts":{"Choices":{"srd521:character:default/class":["srd521:class:fighter"]},"Inputs":{"constitution":14},"Receipts":[],"ArmorId":null,"WeaponId":null,"AbilityGeneration":{"Method":"standard-array","Rolls":[]},"OptionOverrides":{},"SourceIds":["source:srd-5.2.1"],"WieldIntents":[]},"Advancement":{"Version":5,"Entries":[{"EntryId":"a0074c85-cbfe-5739-a3a4-d50ff9c7117c","ClassElementId":"srd521:class:fighter","GrantOccurrence":"srd521:character:default/class","Order":0,"ClassLevel":1,"Active":true}],"ClassChoices":[{"EntryId":"a0074c85-cbfe-5739-a3a4-d50ff9c7117c","GrantPath":["srd521:character:default/class","srd521:class:fighter"],"DecisionId":"masteries","Answers":["srd521:mastery:javelin","srd521:mastery:flail"]}],"HitPointGains":[],"AbilityIncreases":[],"MigrationBaseline":{"EntryId":"a0074c85-cbfe-5739-a3a4-d50ff9c7117c","BaselineId":"6dc7ae52-819f-531c-b760-6d37cb4aa46f","Method":"starting-migration-baseline","RuleInput":{"Kind":"rule-constant","Value":10,"Origin":"ruleset"},"HistoricalGainTimeModifier":{"State":"unknown"},"HistoricalPlayerRawInput":{"State":"not-recorded"},"Status":"pending","Approval":{"CharacterId":"12345678-1234-1234-1234-1234567890ab","OwnerId":"11111111-1111-1111-1111-111111111111","OperationId":"22222222-2222-2222-2222-222222222222","ExpectedSourceRevision":6,"CommittedTargetRevision":7,"Source":{"RulesetId":"DND5E5","Content":{"PackId":"srd-5.2.1","PackVersion":"0.2.0","CharacterElementId":"srd521:character:default"},"RawPackSha256":"D31736058749597DBFB94BD9D7EFFDC56D19E8E56BC002E1E7450A0AA934518C"},"Target":{"RulesetId":"DND5E5","Content":{"PackId":"srd-5.2.1-f05","PackVersion":"1.3.0","CharacterElementId":"srd521:character:default"},"RawPackSha256":"5ABCD0A39402AFCF3E96C0F7F76EFB89BCA254D7D9F87F594DA951BB91259E59"},"SourceStateSha256":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","PolicyVersion":1,"SchemaVersion":1,"ConstitutionAtApproval":{"State":"absent","Value":null},"FighterContextAtApproval":{"State":"active","Reason":null},"MasteryContextAtApproval":{"State":"offered","Reason":null},"SourceSetAtApproval":"defaulted","MasteryPresentAtApproval":true,"SourceMasterySelectionId":"srd521:character:default/class/srd521:class:fighter/masteries","TargetMasterySelectionId":"dnd5e5-s1.AAAAJGEwMDc0Yzg1LWNiZmUtNTczOS1hM2E0LWQ1MGZmOWM3MTE3YwAAAAIAAAAec3JkNTIxOmNoYXJhY3RlcjpkZWZhdWx0L2NsYXNzAAAAFHNyZDUyMTpjbGFzczpmaWdodGVyAAAACW1hc3Rlcmllcw"},"PendingReasonsAtApproval":["constitution-input-absent"]}}}""";
    private const string _golden02 = """{"Content":{"PackId":"srd-5.2.1-f05","PackVersion":"1.3.0","CharacterElementId":"srd521:character:default"},"Facts":{"Choices":{"srd521:character:default/class":["srd521:class:fighter"]},"Inputs":{"constitution":14},"Receipts":[],"ArmorId":null,"WeaponId":null,"AbilityGeneration":{"Method":"standard-array","Rolls":[]},"OptionOverrides":{},"SourceIds":["source:srd-5.2.1"],"WieldIntents":[]},"Advancement":{"Version":5,"Entries":[{"EntryId":"a0074c85-cbfe-5739-a3a4-d50ff9c7117c","ClassElementId":"srd521:class:fighter","GrantOccurrence":"srd521:character:default/class","Order":0,"ClassLevel":1,"Active":true}],"ClassChoices":[{"EntryId":"a0074c85-cbfe-5739-a3a4-d50ff9c7117c","GrantPath":["srd521:character:default/class","srd521:class:fighter"],"DecisionId":"masteries","Answers":["srd521:mastery:javelin","srd521:mastery:flail"]}],"HitPointGains":[],"AbilityIncreases":[],"MigrationBaseline":{"EntryId":"a0074c85-cbfe-5739-a3a4-d50ff9c7117c","BaselineId":"6dc7ae52-819f-531c-b760-6d37cb4aa46f","Method":"starting-migration-baseline","RuleInput":{"Kind":"rule-constant","Value":10,"Origin":"ruleset"},"HistoricalGainTimeModifier":{"State":"unknown"},"HistoricalPlayerRawInput":{"State":"not-recorded"},"Status":"pending","Approval":{"CharacterId":"12345678-1234-1234-1234-1234567890ab","OwnerId":"11111111-1111-1111-1111-111111111111","OperationId":"22222222-2222-2222-2222-222222222222","ExpectedSourceRevision":6,"CommittedTargetRevision":7,"Source":{"RulesetId":"DND5E5","Content":{"PackId":"srd-5.2.1","PackVersion":"0.2.0","CharacterElementId":"srd521:character:default"},"RawPackSha256":"D31736058749597DBFB94BD9D7EFFDC56D19E8E56BC002E1E7450A0AA934518C"},"Target":{"RulesetId":"DND5E5","Content":{"PackId":"srd-5.2.1-f05","PackVersion":"1.3.0","CharacterElementId":"srd521:character:default"},"RawPackSha256":"5ABCD0A39402AFCF3E96C0F7F76EFB89BCA254D7D9F87F594DA951BB91259E59"},"SourceStateSha256":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA","PolicyVersion":1,"SchemaVersion":1,"ConstitutionAtApproval":{"State":"absent","Value":null},"FighterContextAtApproval":{"State":"invalid","Reason":"candidate.source-excluded"},"MasteryContextAtApproval":{"State":"dormant","Reason":"decision.unavailable"},"SourceSetAtApproval":"explicit-empty","MasteryPresentAtApproval":true,"SourceMasterySelectionId":"srd521:character:default/class/srd521:class:fighter/masteries","TargetMasterySelectionId":"dnd5e5-s1.AAAAJGEwMDc0Yzg1LWNiZmUtNTczOS1hM2E0LWQ1MGZmOWM3MTE3YwAAAAIAAAAec3JkNTIxOmNoYXJhY3RlcjpkZWZhdWx0L2NsYXNzAAAAFHNyZDUyMTpjbGFzczpmaWdodGVyAAAACW1hc3Rlcmllcw"},"PendingReasonsAtApproval":["constitution-input-absent","fighter-context-unavailable"]}}}""";

    /// <summary>
    /// Verifies active and restored pending baselines retain their exact resolution binding bytes.
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LegacyPendingResolution_PreimageAndProductionDigestArePinned(bool inactive)
    {
        using var stream = typeof(ContentPackInterpreter).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.3.0.json")!;
        var interpreter = new ContentPackInterpreter();
        var pack = interpreter.Interpret(new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream));
        var content = new CharacterContentBinding(pack.PackId, pack.Version, _root);
        var rules = new BuildRules(pack, content);
        var provider = new CharacterAdvancementCapabilityProvider(new("DND5E5", pack.PackId, pack.Version,
            _root, "character-advancement", 1), FighterMigrationBaseline.TargetPackDigest,
            pack.Elements[_fighter].Property<FighterAdvancementProperty>()!, pack);
        var (entry, baselineId) = FighterMigrationIdentity.ForCharacter(_character);
        entry.Should().Be(Guid.Parse("a0074c85-cbfe-5739-a3a4-d50ff9c7117c"));
        baselineId.Should().Be(Guid.Parse("6dc7ae52-819f-531c-b760-6d37cb4aa46f"));
        var approval = new FighterMigrationApproval(_character, _owner, _approval, 6, 7,
            new("DND5E5", new("srd-5.2.1", "0.2.0", _root), FighterMigrationBaseline.SourcePackDigest),
            new("DND5E5", content, FighterMigrationBaseline.TargetPackDigest), new string('A', 64), 1, 1,
            new(FighterMigrationInputState.Absent, null),
            new(inactive ? FighterMigrationContextState.Invalid : FighterMigrationContextState.Active,
                inactive ? "candidate.source-excluded" : null),
            new(inactive ? FighterMigrationContextState.Dormant : FighterMigrationContextState.Offered,
                inactive ? "decision.unavailable" : null),
            inactive ? FighterMigrationSourceSetState.ExplicitEmpty : FighterMigrationSourceSetState.Defaulted,
            true, $"{_root}/class/{_fighter}/masteries",
            FighterChoiceIdentity.Selection(entry, [$"{_root}/class", _fighter], "masteries"));
        var baseline = new FighterMigrationBaseline(entry, baselineId,
            FighterMigrationBaselineMethod.StartingMigrationBaseline,
            new(FighterMigrationRuleInputKind.RuleConstant, 10, FighterMigrationRuleInputOrigin.Ruleset),
            new(FighterMigrationHistoricalModifierState.Unknown),
            new(FighterMigrationHistoricalPlayerInputState.NotRecorded), FighterMigrationBaselineStatus.Pending,
            approval, inactive
                ? [FighterMigrationPendingReason.ConstitutionInputAbsent, FighterMigrationPendingReason.FighterContextUnavailable]
                : [FighterMigrationPendingReason.ConstitutionInputAbsent]);
        var source = new BuildFacts(new Dictionary<string, IReadOnlyList<string>>
        {
            [$"{_root}/class"] = [_fighter],
            [approval.SourceMasterySelectionId] = ["srd521:mastery:javelin", "srd521:mastery:flail"]
        }, new Dictionary<string, int>(), [], null, null, sourceIds: inactive ? [] : null);
        ICharacterComposition before = Compose(FighterMigrationFactMapper.MapKnownSourceFacts(source, baseline));
        var candidate = rules.AssignAbilities(before, new Dictionary<string, int> { ["constitution"] = 14 });
        var acceptance = EditAcceptanceCandidate.Create(_input, 7);
        if (inactive)
        {
            before = provider.Reconcile(before, candidate,
                new(CompositionEditKind.AbilityInput, null, acceptance));
            BuildRules.Facts(before).Advancement!.MigrationBaseline!.Resolution.Should().BeNull();
            candidate = rules.SetSourceRestrictions(before, [_source]);
            acceptance = EditAcceptanceCandidate.Create(_restore, 8);
        }

        // Exact copy of the unmodified af76c921 runtime's pre-resolution builder,
        // including active synchronization and its legacy serializer/options.
        var facts = BuildRules.Facts(candidate);
        var advancement = facts.Advancement!;
        var active = rules.View(candidate).Selections.Single(value => value.Id == $"{_root}/class")
            .AnswerStatuses.Any(value => value.AnswerId == _fighter && value.State == AnswerState.Active);
        advancement = advancement.With(entries: [advancement.Entries[0] with { Active = active }]);
        var canonicalFacts = new BuildFacts(
            facts.Choices.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value),
            facts.Inputs.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value),
            facts.Receipts, facts.ArmorId, facts.WeaponId, facts.AbilityGeneration,
            facts.OptionOverrides.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => pair.Value),
            facts.SourceIds, null, facts.WieldIntents);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Content = content, Facts = canonicalFacts,
            Advancement = FighterMigratedFactsJson.Write(advancement, new JsonSerializerOptions())
        });
        var resolved = provider.Reconcile(before, candidate,
            new(inactive ? CompositionEditKind.SourceRestriction : CompositionEditKind.AbilityInput, null, acceptance));
        var resolution = BuildRules.Facts(resolved).Advancement!.MigrationBaseline!.Resolution!;
        bytes.Should().Equal(Encoding.UTF8.GetBytes(inactive ? _golden02 : _golden01));
        bytes.Should().HaveCount(inactive ? 2676 : 2599);
        resolution.InputContextSha256.Should().Be(inactive
            ? "96454E5CE6471A42A8C8D2A59A3EFEAD7D5F8C7D590296ACCE0FF116E0CC82DF"
            : "0A011E24E82CCDC47D86A26F0FBA07517404FF113AAC45B9AE9A534B8A143283");
        resolution.InputContextSha256.Should().Be(Convert.ToHexString(SHA256.HashData(bytes)));
        resolution.OperationId.Should().Be(acceptance.OperationId);
        resolution.Revision.Should().Be(inactive ? 9 : 8);
        resolution.BaselineBase.Should().Be(12);
        testContext.WriteLine($"US04-LATER-HP-HASH-0{(inactive ? 2 : 1)}:{bytes.Length}:{resolution.InputContextSha256}:{Convert.ToBase64String(bytes)}");
    }

    private static CharacterComposition Compose(BuildFacts facts)
    {
        return new(new("awaiting-choices"), facts);
    }
}

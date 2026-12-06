using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Building.Migration;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters.Migration;

[TestClass]
public sealed class FighterSourceClassifierTests
{
    private const string _root = "srd521:character:default";
    private const string _fighter = _root + "/class/srd521:class:fighter";
    private const string _masteries = _fighter + "/masteries";
    private static readonly Guid _owner = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid _character = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly CharacterContentBinding _binding = new("srd-5.2.1", "0.2.0", _root);
    private static readonly SourceClassAuthority _authority = new(_owner, _character, SourceClassOrigin.CompositionOnly);
    private static readonly ContentPackDocument _document = LoadDocument();

    [TestMethod]
    public void Mastery_AbsentAndPresentEmptyRemainDistinct_WithMissingConstitution()
    {
        var absent = Classify(Json(Choices()));
        var choices = Choices();
        choices[_masteries] = [];
        var empty = Classify(Json(choices));

        absent.Disposition.Should().Be(FighterSourceDisposition.WriterCompatible);
        empty.Disposition.Should().Be(FighterSourceDisposition.WriterCompatible);
        absent.Facts!.Choices.ContainsKey(_masteries).Should().BeFalse();
        empty.Facts!.Choices.ContainsKey(_masteries).Should().BeTrue();
        empty.Facts.Choices[_masteries].Should().BeEmpty();
        empty.Facts.Inputs.Should().BeEmpty();
    }

    [TestMethod]
    public void WriterAcceptedOrderedPartialAnswers_ArePreservedWithoutMutatingSource()
    {
        var rules = Rules();
        var composition = rules.RecordChoice(new Ruleset().Initialize(_binding), _root + "/class", ["srd521:class:fighter"]);
        composition = rules.RecordChoice(composition, _masteries, ["srd521:mastery:javelin", "srd521:mastery:greatsword"]);
        var json = JsonSerializer.Serialize(composition, composition.GetType());

        var result = Classify(json);

        result.Disposition.Should().Be(FighterSourceDisposition.WriterCompatible);
        result.Facts!.Choices[_masteries].Should().Equal("srd521:mastery:javelin", "srd521:mastery:greatsword");
        JsonSerializer.Serialize(composition, composition.GetType()).Should().Be(json);
        Classify(json).Should().BeEquivalentTo(result);
    }

    [TestMethod]
    public void FullMasteryAndLanguageLists_PreserveTheirIndependentOrder()
    {
        var choices = Choices();
        choices[_masteries] = ["srd521:mastery:javelin", "srd521:mastery:flail", "srd521:mastery:greatsword"];
        choices[_root + "/languages"] = ["srd521:language:elvish", "srd521:language:dwarvish"];

        var result = Classify(Json(choices));

        result.Disposition.Should().Be(FighterSourceDisposition.WriterCompatible);
        result.Facts!.Choices[_masteries].Should().Equal(choices[_masteries]);
        result.Facts.Choices[_root + "/languages"].Should().Equal(choices[_root + "/languages"]);
    }

    [TestMethod]
    public void PresentEmptyFabricatedOrigin_IsUnresolvedWithoutAnyAnswerProjection()
    {
        var choices = Choices();
        choices[_fighter + "/fabricated"] = [];

        var result = Classify(Json(choices));

        result.Disposition.Should().Be(FighterSourceDisposition.UnresolvedNoWrite);
        result.Code.Should().Be("source.origin-undeclared");
    }

    [TestMethod]
    public void UnknownOriginWithoutRoot_IsUnresolvedRatherThanSilentlyNotApplicable()
    {
        var choices = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [_root + "/fabricated"] = ["srd521:class:fighter"]
        };

        Classify(Json(choices)).Disposition.Should().Be(FighterSourceDisposition.UnresolvedNoWrite);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SourceExcludedRetainedRoot_IsCompatibleInactive_WithoutRestoringSources(bool emptyMastery)
    {
        var choices = Choices();
        choices[_masteries] = emptyMastery ? [] : ["srd521:mastery:flail"];
        choices[_fighter + "/fighting-style"] = ["srd521:fighting-style:defense"];
        var json = Json(choices, []);
        var composition = new Ruleset().DeserializePersistedComposition(json);
        var view = Rules().View(composition);
        view.RetainedAnswers.Should().Contain(answer => answer.DecisionId == _root + "/class"
            && answer.State == AnswerState.Invalid && answer.Reasons.Any(reason => reason.Code == "candidate.source-excluded"));

        var result = Classify(json);

        result.Disposition.Should().Be(FighterSourceDisposition.WriterCompatible);
        result.SourceExcluded.Should().BeTrue();
        result.Facts!.SourceIds.Should().BeEmpty();
        result.Facts.Choices[_masteries].Should().Equal(choices[_masteries]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AbsentOrEmptyRoot_WithRetainedChildren_IsNotApplicable(bool emptyRoot)
    {
        var choices = Choices();
        if (emptyRoot)
        {
            choices[_root + "/class"] = [];
        }
        else
        {
            choices.Remove(_root + "/class");
        }
        choices[_masteries] = ["srd521:mastery:flail"];

        Classify(Json(choices)).Disposition.Should().Be(FighterSourceDisposition.NotApplicableNoWrite);
    }

    [TestMethod]
    [DataRow("srd521:character:default/class/srd521:class:invented/masteries")]
    [DataRow("srd521:character:default/species/srd521:species:human/masteries")]
    [DataRow("srd521:character:default/class/srd521:class:fighter/invented")]
    [DataRow("srd521:character:default/class/srd521:class:fighter/masteries/")]
    public void FabricatedOrigin_IsUnresolvedEvenWhenSourceProjectsItDormant(string origin)
    {
        var choices = Choices();
        choices[origin] = ["srd521:mastery:flail"];
        var json = Json(choices);
        var composition = new Ruleset().DeserializePersistedComposition(json);
        Rules().Validate(composition);
        Rules().View(composition).RetainedAnswers.Should().Contain(answer =>
            answer.DecisionId == origin && answer.State == AnswerState.Dormant);

        var result = Classify(json);

        result.Disposition.Should().Be(FighterSourceDisposition.UnresolvedNoWrite);
        result.Code.Should().Be("source.origin-undeclared");
        result.Path.Should().Be(FighterMigrationPath.Choice(origin));
        result.Facts.Should().BeNull();
    }

    [TestMethod]
    [DataRow("srd521:character:default/class/srd521:class:fighter/masteries", "srd521:fighting-style:defense")]
    [DataRow("srd521:character:default/class", "srd521:class:invented")]
    [DataRow("srd521:character:default/languages", "srd521:language:common")]
    [DataRow("srd521:character:default/species/srd521:species:human/skillful", "srd521:mastery:flail")]
    public void CrossOriginOrUnknownAnswer_IsUnresolved(string origin, string answer)
    {
        var choices = Choices();
        choices[origin] = [answer];

        var result = Classify(Json(choices));

        result.Disposition.Should().Be(FighterSourceDisposition.UnresolvedNoWrite);
        result.Code.Should().Be("source.answer-undeclared");
        result.Path.Should().Be(FighterMigrationPath.Choice(origin) + "/0");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ExcessCountOrDuplicateAnswers_AreUnresolvedNotDeclaredCorrupt(bool duplicate)
    {
        var choices = Choices();
        choices[_fighter + "/skills"] = duplicate
            ? ["srd521:skill:athletics", "srd521:skill:athletics"]
            : ["srd521:skill:athletics", "srd521:skill:history", "srd521:skill:survival"];

        var result = Classify(Json(choices));

        result.Disposition.Should().Be(FighterSourceDisposition.UnresolvedNoWrite);
        result.Code.Should().Be(duplicate ? "source.answer-duplicate" : "source.answer-count-invalid");
        result.Path.Should().Be(FighterMigrationPath.Choice(_fighter + "/skills") + (duplicate ? "/1" : ""));
    }

    [TestMethod]
    public void KnownChildUnderRemovedHumanParent_RemainsCompatibleRetainedIntent()
    {
        var choices = Choices();
        choices[_root + "/species"] = [];
        choices[_root + "/species/srd521:species:human/size"] = ["srd521:size:small"];

        var result = Classify(Json(choices));

        result.Disposition.Should().Be(FighterSourceDisposition.WriterCompatible);
        result.Facts!.Choices[_root + "/species"].Should().BeEmpty();
        result.Facts.Choices[_root + "/species/srd521:species:human/size"].Should().Equal("srd521:size:small");
    }

    [TestMethod]
    [DataRow("srd521:character:default/class", "srd521:class:fighter")]
    [DataRow("srd521:character:default/species", "srd521:species:human")]
    [DataRow("srd521:character:default/background", "srd521:background:soldier")]
    [DataRow("srd521:character:default/languages", "srd521:language:elvish")]
    [DataRow("srd521:character:default/species/srd521:species:human/size", "srd521:size:medium")]
    [DataRow("srd521:character:default/species/srd521:species:human/skillful", "srd521:skill:perception")]
    [DataRow("srd521:character:default/species/srd521:species:human/versatile", "srd521:origin-feat:alert")]
    [DataRow("srd521:character:default/background/srd521:background:soldier/ability-increases", "srd521:soldier-increases:all")]
    [DataRow("srd521:character:default/background/srd521:background:soldier/gaming-set", "srd521:gaming-set:dice")]
    [DataRow("srd521:character:default/background/srd521:background:soldier/equipment", "srd521:soldier-package:b")]
    [DataRow("srd521:character:default/class/srd521:class:fighter/skills", "srd521:skill:survival")]
    [DataRow("srd521:character:default/class/srd521:class:fighter/fighting-style", "srd521:fighting-style:defense")]
    [DataRow("srd521:character:default/class/srd521:class:fighter/masteries", "srd521:mastery:greatsword")]
    [DataRow("srd521:character:default/class/srd521:class:fighter/equipment", "srd521:fighter-package:c")]
    public void EveryDeclaredOrigin_HasACompatibleRetainedRepresentation(string origin, string answer)
    {
        var choices = Choices();
        choices[origin] = [answer];

        var result = Classify(Json(choices, []));

        result.Disposition.Should().Be(FighterSourceDisposition.WriterCompatible);
        result.Facts!.Choices[origin].Should().Equal(answer);
    }

    [TestMethod]
    public void DeclaredAnswersWithActiveGrantOverlap_AreNotAutomaticallyCompatible()
    {
        var choices = Choices();
        choices[_root + "/species"] = ["srd521:species:human"];
        choices[_root + "/species/srd521:species:human/skillful"] = ["srd521:skill:athletics"];
        choices[_fighter + "/skills"] = ["srd521:skill:athletics"];

        Classify(Json(choices)).Disposition.Should().Be(FighterSourceDisposition.UnresolvedNoWrite);
    }

    [TestMethod]
    public void DefaultAndExplicitActiveSourceSets_AreCompatibleAndNotNormalized()
    {
        var implicitSource = Classify(Json(Choices()));
        var explicitSource = Classify(Json(Choices(), ["source:srd-5.2.1"]));

        implicitSource.Disposition.Should().Be(FighterSourceDisposition.WriterCompatible);
        explicitSource.Disposition.Should().Be(FighterSourceDisposition.WriterCompatible);
        implicitSource.SourceExcluded.Should().BeFalse();
        explicitSource.SourceExcluded.Should().BeFalse();
        implicitSource.Facts!.SourceIds.Should().BeNull();
        explicitSource.Facts!.SourceIds.Should().Equal("source:srd-5.2.1");
    }

    [TestMethod]
    [DataRow(SourceClassOrigin.Unknown)]
    [DataRow(SourceClassOrigin.Legacy)]
    [DataRow(SourceClassOrigin.Mixed)]
    [DataRow((SourceClassOrigin)999)]
    public void NonCompositionAuthority_IsUnresolvedEvenWithExactFighterComposition(SourceClassOrigin origin)
    {
        var authority = _authority with { Origin = origin };

        Classify(Json(Choices()), authority: authority).Code.Should().Be(
            origin is SourceClassOrigin.Legacy or SourceClassOrigin.Mixed
                ? "source.class-authority-mixed" : "source.class-authority-unknown");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AuthorityForAnotherOwnerOrCharacter_IsUnresolved(bool otherOwner)
    {
        var authority = otherOwner
            ? _authority with { OwnerId = Guid.NewGuid() }
            : _authority with { CharacterId = Guid.NewGuid() };

        Classify(Json(Choices()), authority: authority).Disposition.Should().Be(FighterSourceDisposition.UnresolvedNoWrite);
    }

    [TestMethod]
    public void NullAuthorityOrEmptyScope_IsNotInferredFromComposition()
    {
        FighterSourceClassifier.Classify(_owner, _character, null!, _binding, _document,
            Json(Choices()), FighterSourceClassifier.PolicyVersion, "DND5E5")
            .Code.Should().Be("source.class-authority-unknown");
        FighterSourceClassifier.Classify(Guid.Empty, _character, _authority, _binding, _document,
            Json(Choices()), FighterSourceClassifier.PolicyVersion, "DND5E5")
            .Code.Should().Be("source.class-authority-unknown");
    }

    [TestMethod]
    [DataRow("0.1.0", "srd521:character:default", "DND5E5")]
    [DataRow("0.2.0", "srd521:character:invented", "DND5E5")]
    [DataRow("0.2.0", "srd521:character:default", "TEST")]
    public void WrongSourceTuple_IsUnresolved(string version, string root, string ruleset)
    {
        Classify(Json(Choices()), binding: new("srd-5.2.1", version, root), rulesetId: ruleset)
            .Code.Should().Be("source.policy-binding-unresolved");
    }

    [TestMethod]
    public void ChangedRawDigestOrPolicy_IsUnresolved()
    {
        var changed = ReadDocument(RawContent() + " ");
        changed.RawPackSha256.Should().NotBe(_document.RawPackSha256);
        Classify(Json(Choices()), document: changed).Code.Should().Be("source.policy-binding-unresolved");
        Classify(Json(Choices()), policy: "unknown-policy").Code.Should().Be("source.policy-binding-unresolved");
    }

    [TestMethod]
    [DataRow("{\"Build\":{\"Stage\":\"awaiting-choices\"},\"Facts\":null,\"Unexpected\":1}")]
    [DataRow("{\"Build\":{\"Stage\":\"awaiting-choices\",\"Stage\":\"awaiting-choices\"},\"Facts\":null}")]
    [DataRow("{\"Build\":{\"Stage\":\"awaiting-choices\"},\"Facts\":null}")]
    [DataRow("not json")]
    public void StrictDecodeOrSourceValidatorFailure_IsSourceInvalid(string json)
    {
        Classify(json).Disposition.Should().Be(FighterSourceDisposition.SourceInvalidNoWrite);
    }

    [TestMethod]
    public void UnknownSourceRestriction_IsSourceInvalid_NotAnInactiveFighter()
    {
        Classify(Json(Choices(), ["source:invented"])).Disposition.Should().Be(FighterSourceDisposition.SourceInvalidNoWrite);
    }

    [TestMethod]
    public void DuplicateSourceRestrictions_AreSourceInvalid()
    {
        Classify(Json(Choices(), ["source:srd-5.2.1", "source:srd-5.2.1"]))
            .Disposition.Should().Be(FighterSourceDisposition.SourceInvalidNoWrite);
    }

    private static FighterSourceClassification Classify(string json, SourceClassAuthority? authority = null,
        CharacterContentBinding? binding = null, ContentPackDocument? document = null,
        string policy = FighterSourceClassifier.PolicyVersion, string rulesetId = "DND5E5")
    {
        return FighterSourceClassifier.Classify(_owner, _character, authority ?? _authority, binding ?? _binding,
            document ?? _document, json, policy, rulesetId);
    }

    [TestMethod]
    public void UnknownOrigin_DiagnosticPreservesExactDocumentPointerTokens()
    {
        var choices = Choices();
        choices["a/b~c/é#x"] = [];

        var result = Classify(Json(choices));

        result.Code.Should().Be("source.origin-undeclared");
        result.Path.Should().Be("Source.Composition#/Facts/Choices/a~1b~0c~1é#x");
    }

    private static Dictionary<string, IReadOnlyList<string>> Choices()
    {
        return new(StringComparer.Ordinal) { [_root + "/class"] = new[] { "srd521:class:fighter" } };
    }

    private static string Json(Dictionary<string, IReadOnlyList<string>> choices, IReadOnlyList<string>? sources = null)
    {
        return JsonSerializer.Serialize(new CharacterComposition(new("awaiting-choices"),
            new BuildFacts(choices, new Dictionary<string, int>(), [], null, null, sourceIds: sources)));
    }

    private static BuildRules Rules()
    {
        return new(new ContentPackInterpreter().Interpret(_document), _binding);
    }

    private static ContentPackDocument LoadDocument()
    {
        return ReadDocument(RawContent());
    }

    private static ContentPackDocument ReadDocument(string json)
    {
        return new ContentPackReader(new RulesetContentRegistry([new ContentPackInterpreter()])).Read(json);
    }

    private static string RawContent()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

using AwesomeAssertions;
using Moq;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.Core.Content.Rules;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;
using Starlights.RuleSets.TEST;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class ContentLoadingTests
{
    private const string _testPack = """
        {
          "format": "starlights-content/1",
          "id": "test-initialization",
          "name": "Synthetic test content",
          "version": "1.0.0",
          "licence": "MIT",
          "attribution": "Original Starlights test fixture; not a playable game.",
          "elements": [
            {
              "id": "test:character:default",
              "name": "Test Character",
              "type": "character",
              "ruleset": "TEST",
              "properties": [
                { "kind": "test-marker", "value": "registered" }
              ],
              "rules": []
            }
          ]
        }
        """;

    private const string _additionalTestElement = """
        {
          "id": "test:feature:extra",
          "name": "Test Feature",
          "type": "feature",
          "ruleset": "TEST",
          "rules": []
        }
        """;

    [TestMethod]
    public void SemanticVersion_UsesSemVerPrecedenceAndIgnoresBuildMetadata()
    {
        SemanticVersion.Parse("1.2.3-rc.2").CompareTo(SemanticVersion.Parse("1.2.3-rc.10"))
            .Should().BeLessThan(0);
        SemanticVersion.Parse("1.2.3-rc.10").CompareTo(SemanticVersion.Parse("1.2.3"))
            .Should().BeLessThan(0);
        SemanticVersion.Parse("1.2.3-1").CompareTo(SemanticVersion.Parse("1.2.3-alpha"))
            .Should().BeLessThan(0);
        SemanticVersion.Parse("1.2.3-alpha.1").CompareTo(SemanticVersion.Parse("1.2.3-alpha"))
            .Should().BeGreaterThan(0);
        SemanticVersion.Parse("1.2.3+build.1").CompareTo(SemanticVersion.Parse("1.2.3+build.9"))
            .Should().Be(0);
        SemanticVersion.Parse("999999999999999999999999999999.0.0")
            .CompareTo(SemanticVersion.Parse("999999999999999999999999999998.999999999999999999999999.999999999999999999"))
            .Should().BeGreaterThan(0);
    }

    [TestMethod]
    [DataRow("١.0.0")]
    [DataRow("1.0.0-01")]
    [DataRow("1.0.0-rc..1")]
    [DataRow("1.0.0+build+extra")]
    [DataRow("01.0.0")]
    public void SemanticVersion_RejectsValuesOutsideSemVerTwo(string version)
    {
        SemanticVersion.TryParse(version, out _).Should().BeFalse();
        var binding = () => new CharacterContentBinding("test", version, "test:character");
        binding.Should().Throw<ArgumentException>();
    }

    [TestMethod]
    public void ContentReader_CanonicalizesRulesetInputAndKeepsElementIdentityOrdinal()
    {
        var registry = new RulesetContentRegistry([new TestContentPackInterpreter()]);
        var second = _additionalTestElement.Replace("\"id\": \"test:feature:extra\"",
            "\"id\": \"TEST:character:default\"", StringComparison.Ordinal);
        var json = AddElement(_testPack.Replace("\"ruleset\": \"TEST\"", "\"ruleset\": \"test\"", StringComparison.Ordinal),
            second);

        var document = new ContentPackReader(registry).Read(json);

        document.RulesetId.Should().Be("TEST");
        document.Elements.Should().HaveCount(2);
        document.Elements.ContainsKey("test:character:default").Should().BeTrue();
        document.Elements.ContainsKey("TEST:character:default").Should().BeTrue();
        document.Elements["test:character:default"].RulesetId.Should().Be("TEST");
    }

    [TestMethod]
    public void ContentReader_RejectsInvalidCommonMetadataAndMalformedFormat()
    {
        var registry = new RulesetContentRegistry([new TestContentPackInterpreter()]);
        var reader = new ContentPackReader(registry);
        var invalidPacks = new[]
        {
            _testPack.Replace("\"format\": \"starlights-content/1\"", "\"format\": \"unknown/1\"", StringComparison.Ordinal),
            _testPack.Replace("\"version\": \"1.0.0\"", "\"version\": \"01.0.0\"", StringComparison.Ordinal),
            _testPack.Replace("\"licence\": \"MIT\",", "", StringComparison.Ordinal),
            _testPack.Replace("\"type\": \"character\"", "\"type\": 4", StringComparison.Ordinal)
        };

        foreach (var json in invalidPacks)
        {
            var read = () => reader.Read(json);
            read.Should().Throw<InvalidOperationException>();
        }

        var duplicateProperty = _testPack.Replace("\"name\": \"Synthetic test content\"",
            "\"name\": \"Synthetic test content\", \"name\": \"Duplicate\"", StringComparison.Ordinal);
        var readDuplicateProperty = () => reader.Read(duplicateProperty);
        readDuplicateProperty.Should().Throw<System.Text.Json.JsonException>();
    }

    [TestMethod]
    public void ContentReader_RejectsDuplicateElementIdsAndMixedPackOwners()
    {
        var bothRulesets = new RulesetContentRegistry(
            [new TestContentPackInterpreter(), new ContentPackInterpreter()]);
        var reader = new ContentPackReader(bothRulesets);
        var duplicateId = AddElement(_testPack, _additionalTestElement.Replace(
            "\"id\": \"test:feature:extra\"", "\"id\": \"test:character:default\"", StringComparison.Ordinal));
        var readDuplicate = () => reader.Read(duplicateId);
        readDuplicate.Should().Throw<InvalidOperationException>()
            .WithMessage("*duplicate Element identities*");

        var dndElement = _additionalTestElement.Replace("\"ruleset\": \"TEST\"", "\"ruleset\": \"DND5E5\"", StringComparison.Ordinal);
        var mixedOwners = AddElement(_testPack, dndElement);
        var readMixed = () => reader.Read(mixedOwners);
        readMixed.Should().Throw<InvalidOperationException>()
            .WithMessage("*one registered Ruleset owner*");
    }

    [TestMethod]
    public void CharacterCatalog_RejectsMixedOwnerPacksWithoutPublishingOptions()
    {
        var testInterpreter = new TestContentPackInterpreter();
        var dndInterpreter = new ContentPackInterpreter();
        var contentRulesets = new RulesetContentRegistry([testInterpreter, dndInterpreter]);
        var characterRulesets = new CharacterRulesets([new TestRuleset(), new Ruleset()]);
        var registrations = new CharacterContentRegistration[]
        {
            new CharacterContentRegistration<TestContentPack>([testInterpreter], contentRulesets, characterRulesets),
            new CharacterContentRegistration<ContentPack>([dndInterpreter], contentRulesets, characterRulesets)
        };
        var catalog = new CharacterContentCatalog(new(contentRulesets), contentRulesets,
            characterRulesets, registrations, ContentTestServices.Create(testInterpreter, dndInterpreter));
        var mixedPack = AddElement(_testPack,
            _additionalTestElement.Replace("\"ruleset\": \"TEST\"", "\"ruleset\": \"DND5E5\"", StringComparison.Ordinal));

        var addPack = () => catalog.AddPack(mixedPack);

        addPack.Should().Throw<InvalidOperationException>()
            .WithMessage("*one registered Ruleset owner*");
        catalog.Options.Should().BeEmpty();
    }

    [TestMethod]
    public void CharacterCatalog_DoesNotPublishRejectedFeatureOnlyPack()
    {
        // arrange
        var (catalog, _, _) = CreateTestCatalog();
        var featureOnly = _testPack.Replace("\"type\": \"character\"", "\"type\": \"feature\"", StringComparison.Ordinal);
        var binding = new CharacterContentBinding("test-initialization", "1.0.0", "test:character:default");

        // act
        Action reject = () => catalog.AddPack(featureOnly);

        // assert
        reject.Should().Throw<InvalidOperationException>()
            .WithMessage("Bundled content has no Character Element or duplicates an existing binding.");
        catalog.Options.Should().BeEmpty();
        Action missing = () => catalog.GetContentPackDocument(binding);
        missing.Should().Throw<KeyNotFoundException>();
        catalog.AddPack(_testPack);
        catalog.GetContentPackDocument(binding).Id.Should().Be("test-initialization");
    }

    [TestMethod]
    public void ContentReader_RequiresAnExplicitRegistrationForEveryOwner()
    {
        var registry = new RulesetContentRegistry([new TestContentPackInterpreter()]);
        var reader = new ContentPackReader(registry);
        var unregisteredOwner = _testPack.Replace("\"ruleset\": \"TEST\"", "\"ruleset\": \"DND5E5\"", StringComparison.Ordinal);

        var read = () => reader.Read(unregisteredOwner);

        read.Should().Throw<InvalidOperationException>()
            .WithMessage("*selected Ruleset content interpreter is unavailable*");
        registry.Contains("DND5E5").Should().BeFalse();
    }

    [TestMethod]
    public void RulesetContentRegistry_RejectsDuplicateAndCaseAmbiguousRegistrations()
    {
        var first = new Mock<IRulesetContentRegistration>();
        first.SetupGet(registration => registration.RulesetId).Returns("TEST");
        var duplicate = new Mock<IRulesetContentRegistration>();
        duplicate.SetupGet(registration => registration.RulesetId).Returns("TEST");
        var duplicateRegistration = () => new RulesetContentRegistry([first.Object, duplicate.Object]);
        duplicateRegistration.Should().Throw<InvalidOperationException>();

        var caseVariant = new Mock<IRulesetContentRegistration>();
        caseVariant.SetupGet(registration => registration.RulesetId).Returns("test");
        var ambiguousRegistration = () => new RulesetContentRegistry([first.Object, caseVariant.Object]);
        ambiguousRegistration.Should().Throw<InvalidOperationException>();

        var missing = () => new RulesetContentRegistry([]).GetRequired("TEST");
        missing.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void TestInterpreter_LoadsItsRegisteredMarkerWithoutDnd5eRegistration()
    {
        var interpreter = new TestContentPackInterpreter();
        var registry = new RulesetContentRegistry([interpreter]);
        var document = new ContentPackReader(registry).Read(_testPack);

        var content = interpreter.Interpret(document);

        registry.RulesetIds.Should().Equal("TEST");
        content.Should().BeOfType<TestContentPack>();
        content.PackId.Should().Be("test-initialization");
        content.Version.Should().Be("1.0.0");
        content.Markers.Should().ContainKey("test:character:default")
            .WhoseValue.Should().Be("registered");
    }

    [TestMethod]
    public void TestInterpreter_RejectsUnsupportedKindsAndInvalidPayloads()
    {
        var interpreter = new TestContentPackInterpreter();
        var registry = new RulesetContentRegistry([interpreter]);
        var reader = new ContentPackReader(registry);
        var invalidPacks = new[]
        {
            _testPack.Replace("\"kind\": \"test-marker\"", "\"kind\": \"unknown\"", StringComparison.Ordinal),
            _testPack.Replace("\"value\": \"registered\"", "\"value\": 5", StringComparison.Ordinal)
        };

        foreach (var json in invalidPacks)
        {
            var document = reader.Read(json);
            var interpret = () => interpreter.Interpret(document);
            interpret.Should().Throw<InvalidOperationException>()
                .WithMessage("*TEST content contains an unsupported or invalid declaration*");
        }

        var malformed = _testPack.Replace("\"rules\": []",
            "\"rules\": [{\"id\":\"unsupported\"}]", StringComparison.Ordinal);
        var read = () => reader.Read(malformed);
        read.Should().Throw<ContentRuleReadException>();
    }

    [TestMethod]
    public void TestInterpreter_RejectsDocumentsOwnedByAnotherRuleset()
    {
        var testInterpreter = new TestContentPackInterpreter();
        var registry = new RulesetContentRegistry([testInterpreter]);
        var document = new ContentPackReader(registry).Read(_testPack);
        var dndInterpreter = new ContentPackInterpreter();

        var interpret = () => dndInterpreter.Interpret(document);

        interpret.Should().Throw<InvalidOperationException>()
            .WithMessage("*does not own this content pack*");
    }

    [TestMethod]
    public void Catalog_PreservesUnknownFieldsButInterpretationRejectsThem()
    {
        var catalogJsons = new[]
        {
            _testPack.Replace("\"elements\": [", "\"extraRoot\": true, \"elements\": [", StringComparison.Ordinal),
            _testPack.Replace("\"type\": \"character\"", "\"type\": \"character\", \"extraElement\": true", StringComparison.Ordinal),
            _testPack.Replace("\"kind\": \"test-marker\", \"value\": \"registered\"",
                "\"kind\": \"test-marker\", \"value\": \"registered\", \"extraDeclaration\": true", StringComparison.Ordinal)
        };

        foreach (var json in catalogJsons)
        {
            var (catalog, _, interpreter) = CreateTestCatalog();
            catalog.AddPack(json);
            var binding = new CharacterContentBinding("test-initialization", "1.0.0", "test:character:default");
            var document = catalog.GetContentPackDocument(binding);
            var interpret = () => interpreter.Interpret(document);

            catalog.Options.Should().ContainSingle();
            interpret.Should().Throw<InvalidOperationException>();
        }
    }

    [TestMethod]
    public void Catalog_RetainsDndDeclarationsWithoutApplyingMechanicsValidation()
    {
        var interpreter = new ContentPackInterpreter();
        var contentRulesets = new RulesetContentRegistry([interpreter]);
        var characterRulesets = new CharacterRulesets([new Ruleset()]);
        var registration = new CharacterContentRegistration<ContentPack>(
            [interpreter], contentRulesets, characterRulesets);
        var catalog = new CharacterContentCatalog(new(contentRulesets), contentRulesets,
            characterRulesets, [registration], ContentTestServices.Create(interpreter));
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream(
            "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json")!;
        using var reader = new StreamReader(stream);
        var unsupportedDeclaration = reader.ReadToEnd()
            .Replace("\"id\": \"srd-5.2.1\"", "\"id\": \"test:reference-probe\"", StringComparison.Ordinal)
            .Replace("\"kind\":\"armor\"", "\"kind\":\"unsupported\"", StringComparison.Ordinal);

        catalog.AddPack(unsupportedDeclaration);

        catalog.Options.Should().ContainSingle();
        var binding = new CharacterContentBinding("test:reference-probe", "0.2.0", "srd521:character:default");
        var document = catalog.GetContentPackDocument(binding);
        var interpret = () => interpreter.Interpret(document);
        interpret.Should().Throw<InvalidOperationException>()
            .WithMessage("*D&D mechanics content contains an unsupported or invalid declaration*");
    }

    [TestMethod]
    public void Catalog_SelectsSemVerPrecedenceAndUsesOrdinalBuildMetadataTieBreak()
    {
        var (catalog, _, _) = CreateTestCatalog();
        catalog.AddPack(WithVersion(_testPack, "1.2.3-rc.2"));
        catalog.AddPack(WithVersion(_testPack, "1.2.3-rc.10"));
        catalog.AddPack(WithVersion(_testPack, "1.2.3"));
        catalog.Options.Should().ContainSingle()
            .Which.Content.PackVersion.Should().Be("1.2.3");

        var tiedCatalog = CreateTestCatalog().Catalog;
        tiedCatalog.AddPack(WithVersion(_testPack, "1.2.3+build-z"));
        tiedCatalog.AddPack(WithVersion(_testPack, "1.2.3+build-a"));
        var selected = tiedCatalog.Options.Should().ContainSingle().Which.Content;
        selected.PackVersion.Should().Be("1.2.3+build-a");
        tiedCatalog.GetContentPackDocument(selected).Version.Should().Be("1.2.3+build-a");
    }

    [TestMethod]
    public void CharacterContentRegistration_RejectsDuplicateTypedServicesInsteadOfSelectingByOrder()
    {
        var registered = new TestContentPackInterpreter();
        var duplicate = new TestContentPackInterpreter();
        var contentRulesets = new RulesetContentRegistry([registered]);
        var characterRulesets = new CharacterRulesets([new TestRuleset()]);

        var resolve = () => new CharacterContentRegistration<TestContentPack>(
            [registered, duplicate], contentRulesets, characterRulesets);

        resolve.Should().Throw<InvalidOperationException>()
            .WithMessage("*Exactly one typed content interpreter*");

        var mismatched = () => new CharacterContentRegistration<TestContentPack>(
            [duplicate], contentRulesets, characterRulesets);
        mismatched.Should().Throw<InvalidOperationException>()
            .WithMessage("*typed content interpreter and Character Ruleset registrations do not match*");
    }

    [TestMethod]
    public void CharacterContentRegistration_RejectsMissingTypedInterpreter()
    {
        var contentRulesets = new RulesetContentRegistry([new TestContentPackInterpreter()]);
        var characterRulesets = new CharacterRulesets([new TestRuleset()]);

        var resolve = () => new CharacterContentRegistration<TestContentPack>(
            [], contentRulesets, characterRulesets);

        resolve.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void CharacterCatalog_RejectsAPreconstructedPairWhenTheHostLacksItsTypedService()
    {
        var interpreter = new TestContentPackInterpreter();
        var contentRulesets = new RulesetContentRegistry([interpreter]);
        var characterRulesets = new CharacterRulesets([new TestRuleset()]);
        var pair = new CharacterContentRegistration<TestContentPack>(
            [interpreter], contentRulesets, characterRulesets);

        var create = () => new CharacterContentCatalog(new(contentRulesets), contentRulesets,
            characterRulesets, [pair], ContentTestServices.Create());

        create.Should().Throw<InvalidOperationException>()
            .WithMessage("*typed content interpreter and Character Ruleset registrations do not match*");
    }

    [TestMethod]
    public void CharacterPairing_DoesNotAllowPublicIdentityOnlyImplementations()
    {
        var pairing = typeof(CharacterContentRegistration);
        pairing.IsAbstract.Should().BeTrue();
        pairing.GetConstructors().Should().BeEmpty();
        typeof(CharacterContentRegistration<TestContentPack>).IsSealed.Should().BeTrue();
    }

    [TestMethod]
    public void CharacterCatalog_RejectsPairsFromAnotherRegistryAndDuplicatePairs()
    {
        var original = new TestContentPackInterpreter();
        var other = new TestContentPackInterpreter();
        var characters = new CharacterRulesets([new TestRuleset()]);
        var originalRegistry = new RulesetContentRegistry([original]);
        var pair = new CharacterContentRegistration<TestContentPack>([original], originalRegistry, characters);
        var otherRegistry = new RulesetContentRegistry([other]);

        var mismatch = () => new CharacterContentCatalog(new(otherRegistry), otherRegistry,
            characters, [pair], ContentTestServices.Create(original));
        mismatch.Should().Throw<InvalidOperationException>();

        var duplicate = () => new CharacterContentCatalog(new(originalRegistry), originalRegistry,
            characters, [pair, pair], ContentTestServices.Create(original));
        duplicate.Should().Throw<InvalidOperationException>()
            .WithMessage("*registrations must match exactly*");
    }

    [TestMethod]
    public void CharacterContentCatalog_RejectsMissingOrExtraRulesetPairsBeforeLoading()
    {
        var interpreter = new TestContentPackInterpreter();
        var contentRulesets = new RulesetContentRegistry([interpreter]);
        var characterRulesets = new CharacterRulesets([new TestRuleset(), new Ruleset()]);
        var registration = new CharacterContentRegistration<TestContentPack>(
            [interpreter], contentRulesets, characterRulesets);

        var createCatalog = () => new CharacterContentCatalog(new(contentRulesets), contentRulesets,
            characterRulesets, [registration], ContentTestServices.Create(interpreter));

        createCatalog.Should().Throw<InvalidOperationException>()
            .WithMessage("*registrations must match exactly*");
    }

    private static (CharacterContentCatalog Catalog, RulesetContentRegistry Registry,
        TestContentPackInterpreter Interpreter) CreateTestCatalog()
    {
        var interpreter = new TestContentPackInterpreter();
        var contentRulesets = new RulesetContentRegistry([interpreter]);
        var characterRulesets = new CharacterRulesets([new TestRuleset()]);
        var registration = new CharacterContentRegistration<TestContentPack>(
            [interpreter], contentRulesets, characterRulesets);
        var catalog = new CharacterContentCatalog(new(contentRulesets), contentRulesets,
            characterRulesets, [registration], ContentTestServices.Create(interpreter));
        return (catalog, contentRulesets, interpreter);
    }

    private static string AddElement(string json, string element)
    {
        return json.Replace("\"elements\": [", $"\"elements\": [{element},", StringComparison.Ordinal);
    }

    private static string WithVersion(string json, string version)
    {
        return json.Replace("\"version\": \"1.0.0\"", $"\"version\": \"{version}\"", StringComparison.Ordinal);
    }
}

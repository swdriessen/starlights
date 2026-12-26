using AwesomeAssertions;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;
using Starlights.RuleSets.TEST;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class CharacterInitializationTests
{
    private static readonly CharacterContentBinding _content = new("test", "1.0.0", "test:character");

    [TestMethod]
    [DataRow(null, "The Nameless One")]
    [DataRow("", "The Nameless One")]
    [DataRow("  ", "The Nameless One")]
    [DataRow("Mira", "Mira")]
    public void Create_InitializesAnIncompleteOwnedCharacter(string? name, string expected)
    {
        var ruleset = new Ruleset();
        var owner = Guid.NewGuid();
        var build = new CharacterBuild(ruleset, _content, ruleset.Initialize(_content));
        var character = Character.Create(owner, name, build);

        character.Name.Should().Be(expected);
        character.OwnerId.Should().Be(owner);
        character.RulesetId.Should().Be("DND5E5");
        character.Components.Should().BeEmpty();
        character.Build!.Composition.Should().BeOfType<CharacterComposition>()
            .Which.Build.Stage.Should().Be("awaiting-choices");
    }

    [TestMethod]
    public void Create_BoundsNamesAndDoesNotUseNamesAsIdentity()
    {
        var ruleset = new TestRuleset();
        var build = new CharacterBuild(ruleset, _content, ruleset.Initialize(_content));
        var owner = Guid.NewGuid();
        Character.Create(owner, new string('x', 100), build).Name.Should().HaveLength(100);
        var invalid = () => Character.Create(owner, new string('x', 101), build);
        invalid.Should().Throw<ArgumentException>();
        Character.Create(owner, "Mira", build).Id.Should().NotBe(Character.Create(owner, "Mira", build).Id);
        var ownerless = () => Character.Create(Guid.Empty, "Mira", build);
        ownerless.Should().Throw<ArgumentException>();
    }

    [TestMethod]
    public void Composition_RejectsMissingAndIncompatibleStateWithoutChangingAnExistingBuild()
    {
        var ruleset = new Ruleset();
        var composition = new CharacterComposition(new BuildPart("awaiting-choices"));
        var character = Character.Create(Guid.NewGuid(), "Mira", new(ruleset, _content, composition));
        var incompatible = () => new CharacterBuild(ruleset, _content, new TestCharacterComposition("initialized-by-test"));
        incompatible.Should().Throw<InvalidSavedBuildCompositionException>();
        var missing = () => new CharacterComposition(null!);
        missing.Should().Throw<ArgumentException>();
        character.Build!.Composition.Should().BeSameAs(composition);
        character.Components.Should().BeEmpty();
    }

    [TestMethod]
    public void CharacterBuild_PropagatesUnexpectedRulesetFailuresUnclassified()
    {
        var argumentFailure = new ArgumentException("unexpected test Ruleset failure");
        var argumentRuleset = new ThrowingRuleset(argumentFailure);
        var constructWithArgumentFailure = () => new CharacterBuild(argumentRuleset, _content,
            new TestCharacterComposition("initialized-by-test"));
        constructWithArgumentFailure.Should().Throw<ArgumentException>()
            .Which.Should().BeSameAs(argumentFailure);

        var operationFailure = new InvalidOperationException("unexpected test Ruleset failure");
        var operationRuleset = new ThrowingRuleset(operationFailure);
        var constructWithOperationFailure = () => new CharacterBuild(operationRuleset, _content,
            new TestCharacterComposition("initialized-by-test"));
        constructWithOperationFailure.Should().Throw<InvalidOperationException>()
            .Which.Should().BeSameAs(operationFailure);
    }

    [TestMethod]
    [DataRow("DND5E5")]
    [DataRow("TEST")]
    [DataRow("both")]
    [DataRow("reversed")]
    public void Rulesets_WorkAloneAndInEitherRegistrationOrder(string configuration)
    {
        ICharacterRuleset[] modules = configuration switch
        {
            "DND5E5" => [new Ruleset()],
            "TEST" => [new TestRuleset()],
            "both" => [new Ruleset(), new TestRuleset()],
            _ => [new TestRuleset(), new Ruleset()]
        };
        var registry = new CharacterRulesets(modules);
        foreach (var module in modules)
        {
            var resolved = registry.GetRequired(module.Id.ToLowerInvariant());
            resolved.Should().BeSameAs(module);
            var build = new CharacterBuild(resolved, _content, resolved.Initialize(_content));
            build.RulesetId.Should().Be(module.Id);
            build.Composition.GetType().Should().Be(module.CompositionType);
        }
    }

    [TestMethod]
    public void Rulesets_RejectMissingDuplicateAndCaseOnlyRegistrations()
    {
        var missing = () => new CharacterRulesets([]).GetRequired("TEST");
        missing.Should().Throw<InvalidOperationException>();
        var duplicate = () => new CharacterRulesets([new TestRuleset(), new TestRuleset()]);
        duplicate.Should().Throw<InvalidOperationException>();
        var casing = () => new CharacterRulesets([new TestRuleset(), new LowercaseTestRuleset()]);
        casing.Should().Throw<InvalidOperationException>();

        var noDecoder = () => new CharacterRulesets([new MissingDecoderRuleset()]);
        noDecoder.Should().Throw<InvalidOperationException>()
            .WithMessage("*persisted Character composition decoder*");
    }

    [TestMethod]
    public void Catalog_LoadsAndPinsContentInsteadOfRebindingToANewerPack()
    {
        var catalog = CreateDndCatalog();
        catalog.AddEmbeddedPack(typeof(Ruleset).Assembly, "Starlights.RuleSets.DND5E5.Content.srd-5.2.1.json");
        var option = catalog.Options.Should().ContainSingle().Subject;
        option.Content.Should().Be(new CharacterContentBinding("srd-5.2.1", "0.1.0", "srd521:character:default"));
        option.Definition.GetProperty("rules").GetArrayLength().Should().Be(0);
        var unavailable = () => catalog.GetRequired("DND5E5", new("srd-5.2.1", "0.2.0", "srd521:character:default"));
        unavailable.Should().Throw<InvalidOperationException>();
        var duplicate = () => catalog.AddEmbeddedPack(typeof(Ruleset).Assembly, "Starlights.RuleSets.DND5E5.Content.srd-5.2.1.json");
        duplicate.Should().Throw<InvalidOperationException>();
        catalog.Options.Should().ContainSingle();
    }

    [TestMethod]
    public void Catalog_RejectsDuplicateElementIdentitiesWithItsExistingFailure()
    {
        var duplicateJson = ReferencePackJson().Replace(
            "\"id\":\"srd521:species:human\"",
            "\"id\":\"srd521:ability:strength\"",
            StringComparison.Ordinal);
        var catalog = CreateDndCatalog();

        var addPack = () => catalog.AddPack(duplicateJson);

        addPack.Should().Throw<InvalidOperationException>()
            .WithMessage("*Content contains duplicate Element identities.*");
        catalog.Options.Should().BeEmpty();
    }

    [TestMethod]
    public void Catalog_RetainsSyntheticTestDeclarationsWithoutInterpretingMechanics()
    {
        var characterRulesets = new CharacterRulesets([new TestRuleset()]);
        var interpreter = new TestContentPackInterpreter();
        var contentRulesets = new RulesetContentRegistry([interpreter]);
        var registration = new CharacterContentRegistration<TestContentPack>(
            [interpreter], contentRulesets, characterRulesets);
        var catalog = new CharacterContentCatalog(new(contentRulesets), contentRulesets,
            characterRulesets, [registration], ContentTestServices.Create(interpreter));
        var binding = new CharacterContentBinding("test-initialization", "1.0.0", "test:character:default");

        catalog.AddEmbeddedPack(typeof(TestRuleset).Assembly, "Starlights.RuleSets.TEST.Content.test.json");

        var option = catalog.Options.Should().ContainSingle().Subject;
        option.RulesetId.Should().Be("TEST");
        option.Content.Should().Be(binding);
        option.Definition.GetProperty("rules").GetArrayLength().Should().Be(0);
        var pack = catalog.GetPack(binding);
        pack.GetProperty("id").GetString().Should().Be("test-initialization");
        pack.GetProperty("elements").EnumerateArray().Should().ContainSingle()
            .Which.GetProperty("properties")[0].GetProperty("value").GetString().Should().Be("registered");
    }

    [TestMethod]
    [DataRow("latest")]
    [DataRow("1.0")]
    [DataRow("01.0.0")]
    public void ContentBinding_RejectsNonPinnedVersions(string version)
    {
        var invalid = () => new CharacterContentBinding("test", version, "test:character");
        invalid.Should().Throw<ArgumentException>();
    }

    private sealed class LowercaseTestRuleset : ICharacterRuleset, IPersistedCharacterCompositionDecoder
    {
        public string Id => "test";
        public Type CompositionType => typeof(TestCharacterComposition);
        public ICharacterComposition Initialize(CharacterContentBinding content)
        {
            return new TestCharacterComposition("initialized-by-test");
        }

        public void Validate(ICharacterComposition composition)
        {
            throw new NotSupportedException();
        }

        public ICharacterComposition DeserializePersistedComposition(string json)
        {
            return new TestRuleset().DeserializePersistedComposition(json);
        }
    }

    private sealed class ThrowingRuleset(Exception failure)
        : ICharacterRuleset, IPersistedCharacterCompositionDecoder
    {
        public string Id => "THROW";
        public Type CompositionType => typeof(TestCharacterComposition);
        public ICharacterComposition Initialize(CharacterContentBinding content)
        {
            return new TestCharacterComposition("initialized-by-test");
        }

        public void Validate(ICharacterComposition composition)
        {
            throw failure;
        }

        public ICharacterComposition DeserializePersistedComposition(string json)
        {
            return new TestRuleset().DeserializePersistedComposition(json);
        }
    }

    private sealed class MissingDecoderRuleset : ICharacterRuleset
    {
        public string Id => "MISSING";
        public Type CompositionType => typeof(TestCharacterComposition);
        public ICharacterComposition Initialize(CharacterContentBinding content)
        {
            return new TestCharacterComposition("initialized-by-test");
        }

        public void Validate(ICharacterComposition composition)
        {
        }
    }

    private static string ReferencePackJson()
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream("Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static CharacterContentCatalog CreateDndCatalog()
    {
        var ruleset = new Ruleset();
        var characterRulesets = new CharacterRulesets([ruleset]);
        var interpreter = new ContentPackInterpreter();
        var contentRulesets = new RulesetContentRegistry([interpreter]);
        var registration = new CharacterContentRegistration<ContentPack>(
            [interpreter], contentRulesets, characterRulesets);
        return new CharacterContentCatalog(new(contentRulesets), contentRulesets,
            characterRulesets, [registration], ContentTestServices.Create(interpreter));
    }
}

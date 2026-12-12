using AwesomeAssertions;
using Starlights.Application.Content;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;
using Starlights.RuleSets.Core.Content;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class AuthoredCapabilityManifestTests
{
    private static readonly CharacterCapabilityKey _key =
        new("DND5E5", "test-authored-us02b", "1.0.0", "test:character:authored", "character-advancement", 2);

    [TestMethod]
    public void Manifest_RequiresIndependentExactInventoryAndValidMetadata()
    {
        var binding = Binding(_key);
        var manifest = Create([_key], [binding]);
        manifest.Keys.Keys.Should().Equal(_key);
        manifest.Bindings.Should().Equal(binding);
        var omitted = () => Create([_key], []);
        var undeclared = () => Create([], [binding]);
        var duplicate = () => Create([_key, _key], [binding]);
        var invalidDigest = () => Create([_key], [binding with { ExpectedRawPackSha256 = "bad" }]);
        var missingResource = () => Create([_key], [binding with { ResourceName = "missing" }]);
        var wrongDigest = () => Create([_key], [binding with { ExpectedRawPackSha256 = new string('A', 64) }]);
        omitted.Should().Throw<InvalidOperationException>();
        undeclared.Should().Throw<InvalidOperationException>();
        duplicate.Should().Throw<InvalidOperationException>();
        invalidDigest.Should().Throw<InvalidOperationException>();
        missingResource.Should().Throw<InvalidOperationException>();
        wrongDigest.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void Manifest_RejectsF05CollisionAndConflictingPackResources()
    {
        var f05 = new CharacterCapabilityKey("DND5E5", "srd-5.2.1-f05", "99.0.0",
            "retired:character:unknown", "character-advancement", 2);
        var collision = () => Create([f05], [Binding(f05)]);
        collision.Should().Throw<InvalidOperationException>();

        var second = new CharacterCapabilityKey("DND5E5", "test-authored-us02b", "1.0.0",
            "test:character:two", "character-advancement", 2);
        var conflicting = () => Create([_key, second],
            [Binding(_key), Binding(second) with { ExpectedRawPackSha256 = new string('A', 64) }]);
        conflicting.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void Manifest_DerivesSeparatePoliciesForIndependentlyTrustedSyntheticPacks()
    {
        // arrange
        var numeric = new CharacterCapabilityKey("DND5E5", "test-capability-numeric", "2.0.0",
            "test:character:numeric", "character-advancement", 2);
        var numericDescriptor = Binding(numeric) with
        {
            ResourceName = "Modules.Characters.Tests.Fixtures.capability-numeric.json",
            ExpectedRawPackSha256 = "F8D34BD1F2B323579299212120CE5C2318940F3D956D64FB9AB2118240729AD9"
        };
        var armed = new CharacterCapabilityKey("DND5E5", "srd-5.2.1-fighter-authored", "1.8.0",
            "srd521:character:authored-fighter", "character-advancement", 2);
        var armedDescriptor = Binding(armed) with
        {
            ResourceName = "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-fighter-authored-1.8.0.json",
            ResourceAssembly = typeof(Ruleset).Assembly,
            ExpectedRawPackSha256 = "3281420A7B3F4AB36334D3474F88143CD0A83E4AB9FBFE67E889284EFFE7FEFD"
        };

        // act
        var manifest = Create([_key, numeric, armed], [Binding(_key), numericDescriptor, armedDescriptor]);
        var policy = new Ruleset(manifest.Keys);

        // assert
        manifest.Keys.NumericFeatBindings.Should().BeEquivalentTo([numeric.Content, armed.Content]);
        manifest.Keys.WeaponAllocationBindings.Should().Equal(armed.Content);
        policy.RequiresNumericFeatDecisions(_key.Content).Should().BeFalse();
        policy.RequiresNumericFeatDecisions(numeric.Content).Should().BeTrue();
        policy.SupportsWeaponAllocations(_key.Content).Should().BeFalse();
        policy.SupportsWeaponAllocations(numeric.Content).Should().BeFalse();
        policy.SupportsWeaponAllocations(armed.Content).Should().BeTrue();
        policy.RequiresNumericFeatDecisions(new("test-capability-numeric", "2.1.0", numeric.CharacterElementId))
            .Should().BeFalse();
    }

    private static AuthoredCapabilityManifest Create(
        IEnumerable<CharacterCapabilityKey> keys, IEnumerable<RequiredCapabilityDescriptor> bindings)
    {
        var interpreter = new ContentPackInterpreter();
        var reader = new ContentPackReader(new RulesetContentRegistry([interpreter]));
        return new(keys, bindings, reader, interpreter);
    }

    private static RequiredCapabilityDescriptor Binding(CharacterCapabilityKey key)
    {
        return new(key, "Modules.Characters.Tests.Fixtures.us02b-authored.json",
            typeof(AuthoredCapabilityManifestTests).Assembly,
            "C7637C8CE59671DE93FB9398FB2FB7786774A98FA67A465BB6AF02E82D99D80D",
            typeof(ContentPackInterpreter),
            typeof(CharacterComposition), typeof(AuthoredAdvancementCapabilityProvider),
            AuthoredAdvancementCapabilityProvider.AuthoredAdapterId);
    }
}

using System.Reflection;
using System.Security.Cryptography;
using AwesomeAssertions;
using Moq;
using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class ContentResourceBytesTests
{
    private const string ResourceName = "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-reference.json";
    private const string ReferenceHash = "D31736058749597DBFB94BD9D7EFFDC56D19E8E56BC002E1E7450A0AA934518C";

    [TestMethod]
    public void EmbeddedCatalog_PreservesTheReferenceResourceByteDigest()
    {
        var (catalog, interpreter) = CreateCatalog();
        catalog.AddEmbeddedPack(typeof(Ruleset).Assembly, ResourceName);

        var document = catalog.GetContentPackDocument(ReferenceBinding());
        document.RawPackSha256.Should().Be(ReferenceHash);
        interpreter.Interpret(document).Elements.Values
            .Should().OnlyContain(element => element.SourceId == "source:srd-5.2.1");
    }

    [TestMethod]
    public void EmbeddedCatalog_RejectsDifferentBytesEvenWhenDecodingProducesTheSameText()
    {
        using var resource = typeof(Ruleset).Assembly.GetManifestResourceStream(ResourceName)!;
        using var buffer = new MemoryStream();
        resource.CopyTo(buffer);
        var changedBytes = new byte[] { 0xef, 0xbb, 0xbf }.Concat(buffer.ToArray()).ToArray();
        var assembly = new Mock<Assembly>();
        assembly.Setup(value => value.GetManifestResourceStream(ResourceName))
            .Returns(() => new MemoryStream(changedBytes));
        var (catalog, interpreter) = CreateCatalog();

        catalog.AddEmbeddedPack(assembly.Object, ResourceName);

        var document = catalog.GetContentPackDocument(ReferenceBinding());
        document.RawPackSha256.Should().Be(Convert.ToHexString(SHA256.HashData(changedBytes)));
        document.RawPackSha256.Should().NotBe(ReferenceHash);
        var interpret = () => interpreter.Interpret(document);
        interpret.Should().Throw<InvalidOperationException>()
            .WithMessage("*published reference content identity has conflicting bytes*");
    }

    private static CharacterContentBinding ReferenceBinding() =>
        new("srd-5.2.1", "0.2.0", "srd521:character:default");

    private static (CharacterContentCatalog Catalog, ContentPackInterpreter Interpreter) CreateCatalog()
    {
        var interpreter = new ContentPackInterpreter();
        var contentRulesets = new RulesetContentRegistry([interpreter]);
        var characterRulesets = new CharacterRulesets([new Ruleset()]);
        var registration = new CharacterContentRegistration<ContentPack>(
            [interpreter], contentRulesets, characterRulesets);
        var catalog = new CharacterContentCatalog(new(contentRulesets), contentRulesets,
            characterRulesets, [registration], ContentTestServices.Create(interpreter));
        return (catalog, interpreter);
    }
}

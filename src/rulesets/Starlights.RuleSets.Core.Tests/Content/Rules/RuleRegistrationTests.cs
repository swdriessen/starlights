using System.Text.Json;
using AwesomeAssertions;
using Starlights.RuleSets.Core.Content.Rules;

namespace Starlights.RuleSets.Core.Tests.Content.Rules;

[TestClass]
public sealed class RuleRegistrationTests
{
    [TestMethod]
    public void Read_DispatchesAnExtensionWithoutChangingBuiltInReaders()
    {
        // arrange
        var extensions = new List<IContentRuleReader> { new DemoReader("demo") };
        var reader = new ContentRuleReaders(extensions);
        extensions.Clear();
        var element = RuleTestContent.ReadElement(
            """[{"id":"custom","kind":"demo"},{"id":"benefit","kind":"grant","target":"demo:feature:benefit"}]""");

        // act
        var component = reader.Read(element);

        // assert
        component.Rules.Select(rule => rule.Id).Should().Equal("custom", "benefit");
        component.Rules.OfType<DemoRule>().Should().ContainSingle();
    }

    [TestMethod]
    [DataRow("grant")]
    [DataRow("")]
    [DataRow(" ")]
    public void Register_RejectsDuplicateOrBlankKinds(string kind)
    {
        // arrange
        var extension = new DemoReader(kind);

        // act
        var register = () => new ContentRuleReaders([extension]);

        // assert
        register.Should().Throw<ContentRuleReadException>();
    }

    [TestMethod]
    [DataRow("""[{"id":"future","kind":"future"}]""")]
    [DataRow("""{}""")]
    public void Read_PreservesCommonLoadingUntilStrictRuleValidationIsRequested(string rules)
    {
        // arrange
        var element = RuleTestContent.ReadElement(rules);
        var reader = new ContentRuleReaders();

        // act
        var read = () => reader.Read(element);

        // assert
        read.Should().Throw<ContentRuleReadException>();
    }

    [TestMethod]
    public void Read_RejectsDuplicateLocalIdentitiesAcrossRuleKinds()
    {
        // arrange
        var element = RuleTestContent.ReadElement("""
            [{"id":"same","kind":"grant","target":"demo:feature:benefit"},
             {"id":"same","kind":"selection","options":{"type":"training"}}]
            """);
        var reader = new ContentRuleReaders();

        // act
        var read = () => reader.Read(element);

        // assert
        read.Should().Throw<ContentRuleReadException>().WithMessage("*duplicate local Rule identities*");
    }

    private sealed class DemoReader(string kind) : IContentRuleReader
    {
        public string Kind => kind;

        public ContentRuleDefinition Read(JsonElement declaration)
        {
            return new DemoRule(declaration.GetProperty("id").GetString()!);
        }
    }

    private sealed record DemoRule(string Id) : ContentRuleDefinition(Id, null)
    {
        public override string Kind => "demo";
    }
}

using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.TEST;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class PersistedCompositionDecoderTests
{
    [TestMethod]
    public void TestRulesetDecoder_RestoresMarkerAndRejectsMalformedJson()
    {
        var decoder = new TestRuleset();
        const string persisted = """{"Marker":"initialized-by-test"}""";

        var composition = decoder.DeserializePersistedComposition(persisted);

        composition.Should().BeOfType<TestCharacterComposition>()
            .Which.Marker.Should().Be("initialized-by-test");
        var nullRoot = () => decoder.DeserializePersistedComposition("null");
        nullRoot.Should().Throw<JsonException>();
        var wrongRoot = () => decoder.DeserializePersistedComposition("[]");
        wrongRoot.Should().Throw<JsonException>();
        var wrongType = () => decoder.DeserializePersistedComposition("""{"Marker":true}""");
        wrongType.Should().Throw<JsonException>();
        var unknown = () => decoder.DeserializePersistedComposition(
            """{"Marker":"initialized-by-test","Unexpected":true}""");
        unknown.Should().Throw<JsonException>();
        var duplicate = () => decoder.DeserializePersistedComposition(
            """{"Marker":"initialized-by-test","Marker":"initialized-by-test"}""");
        duplicate.Should().Throw<JsonException>();
    }

    [TestMethod]
    public void TestRulesetDecoder_ClassifiesUnsupportedPersistedMarkerAsInvalidState()
    {
        var decoder = new TestRuleset();

        var unsupported = () => decoder.DeserializePersistedComposition("""{"Marker":"other"}""");

        unsupported.Should().Throw<InvalidCharacterStateException>();
    }
}

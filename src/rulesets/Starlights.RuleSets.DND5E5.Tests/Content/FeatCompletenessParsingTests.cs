using System.Text.Json;
using AwesomeAssertions;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Tests.Content;

[TestClass]
public sealed class FeatCompletenessParsingTests
{
    [TestMethod]
    [DataRow("", false)]
    [DataRow(",\"benefitsComplete\":false", false)]
    [DataRow(",\"benefitsComplete\":true", true)]
    public void Parse_AttestationDefaultsFalseAndAcceptsBoolean(string field, bool expected)
    {
        // arrange
        using var document = JsonDocument.Parse(Declaration(field));

        // act
        var result = FeatDefinitionProperty.Parse(document.RootElement);

        // assert
        result.BenefitsComplete.Should().Be(expected);
    }

    [TestMethod]
    [DataRow(",\"benefitsComplete\":null")]
    [DataRow(",\"benefitsComplete\":\"true\"")]
    [DataRow(",\"benefitsComplete\":1")]
    [DataRow(",\"benefitsComplete\":true,\"benefitsComplete\":false")]
    [DataRow(",\"BenefitsComplete\":true")]
    [DataRow(",\"unknown\":true")]
    public void Parse_RejectsMalformedAttestationAndUnknownFields(string field)
    {
        // arrange
        using var document = JsonDocument.Parse(Declaration(field));

        // act
        var parse = () => FeatDefinitionProperty.Parse(document.RootElement);

        // assert
        parse.Should().Throw<InvalidOperationException>();
    }

    private static string Declaration(string field)
    {
        return """{"kind":"feat-definition","category":"general","repeatability":{"kind":"once"},"prerequisite":{"kind":"none"},"effects": []"""
            + field + "}";
    }
}

using AwesomeAssertions;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class NumericFeatRequestParsingTests
{
    [TestMethod]
    public void StrictParserRejectsAmbiguousAndIncompleteNumericRequests()
    {
        // arrange
        const string valid = """
            {"operationId":"11111111-1111-4111-8111-111111111111","expectedRevision":4,
             "expectedContent":{"packId":"pack","packVersion":"1.0.0","characterElementId":"root"},
             "decisionId":"opaque","increases":[{"abilityId":"strength","amount":2}]}
            """;
        string[] invalid =
        [
            valid.Replace("\"amount\":2", "\"amount\":2,\"amount\":1", StringComparison.Ordinal),
            valid.Replace("\"amount\":2", "\"amount\":2,\"unknown\":0", StringComparison.Ordinal),
            valid.Replace(",\"amount\":2", "", StringComparison.Ordinal),
            valid.Replace("\"amount\":2", "\"amount\":2.0", StringComparison.Ordinal),
            valid.Replace("\"decisionId\":\"opaque\"", "\"decisionId\":null", StringComparison.Ordinal),
            valid.Replace("\"increases\":[", "\"unexpected\":true,\"increases\":[", StringComparison.Ordinal)
        ];

        // act and assert
        AuthoredRequestParser.TryParse<NumericFeatDecisionRequest>(
            System.Text.Encoding.UTF8.GetBytes(valid), out var request).Should().BeTrue();
        request!.Increases.Should().ContainSingle().Which.Amount.Should().Be(2);
        foreach (var json in invalid)
        {
            AuthoredRequestParser.TryParse<NumericFeatDecisionRequest>(
                System.Text.Encoding.UTF8.GetBytes(json), out _).Should().BeFalse(json);
        }
    }
}

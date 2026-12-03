using System.Text;
using AwesomeAssertions;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterNumericEditParserTests
{
    private const string _request = """
        {"expectedRevision":12,
         "expectedContent":{"packId":"srd-5.2.1-f05","packVersion":"1.1.0","characterElementId":"srd521:character:default"},
         "operationId":"22222222-2222-4222-8222-222222222222",
         "selectionId":"opaque-selection","featId":"feat","childDecisionId":"child",
         "increases":[{"abilityId":"ability","amount":2}]}
        """;

    [TestMethod]
    public void ParsesExactTypedRequest()
    {
        Parse(_request, out var request).Should().BeTrue();
        request!.ExpectedRevision.Should().Be(12);
        request.ExpectedContent.PackVersion.Should().Be("1.1.0");
        request.Increases.Should().ContainSingle().Which.Should().Be(new FighterAbilityIncreaseRequest("ability", 2));
    }

    [TestMethod]
    public void RejectsMalformedMissingNullUnknownDuplicateAndNonIntegerWireFields()
    {
        string[] invalid =
        [
            "null", "[]", "{",
            _request.Replace("\"expectedRevision\":12,", "", StringComparison.Ordinal),
            _request.Replace("\"expectedRevision\":12", "\"expectedRevision\":\"12\"", StringComparison.Ordinal),
            _request.Replace("\"expectedRevision\":12", "\"ExpectedRevision\":12", StringComparison.Ordinal),
            _request.Replace("\"expectedRevision\":12", "\"expectedRevision\":12,\"expectedRevision\":12", StringComparison.Ordinal),
            _request.Replace("\"expectedContent\":{", "\"expectedContent\":null,\"other\":{", StringComparison.Ordinal),
            _request.Replace("\"packId\":\"srd-5.2.1-f05\",", "", StringComparison.Ordinal),
            _request.Replace("\"packId\":\"srd-5.2.1-f05\"", "\"packId\":null", StringComparison.Ordinal),
            _request.Replace("\"packVersion\":\"1.1.0\"", "\"packVersion\":null", StringComparison.Ordinal),
            _request.Replace("\"packVersion\":\"1.1.0\"", "\"packVersion\":\"latest\"", StringComparison.Ordinal),
            _request.Replace("\"packId\":\"srd-5.2.1-f05\"", "\"packId\":\"srd-5.2.1-f05\",\"extra\":1", StringComparison.Ordinal),
            _request.Replace("\"packId\":\"srd-5.2.1-f05\"", "\"packId\":\"srd-5.2.1-f05\",\"packId\":\"srd-5.2.1-f05\"", StringComparison.Ordinal),
            _request.Replace("\"operationId\":\"22222222-2222-4222-8222-222222222222\"", "\"operationId\":\"not-a-uuid\"", StringComparison.Ordinal),
            _request.Replace("\"operationId\":\"22222222-2222-4222-8222-222222222222\"", "\"operationId\":null", StringComparison.Ordinal),
            _request.Replace("\"selectionId\":\"opaque-selection\"", "\"selectionId\":null", StringComparison.Ordinal),
            _request.Replace("\"featId\":\"feat\"", "\"featId\":null", StringComparison.Ordinal),
            _request.Replace("\"childDecisionId\":\"child\"", "\"childDecisionId\":null", StringComparison.Ordinal),
            _request.Replace("\"increases\":[{\"abilityId\":\"ability\",\"amount\":2}]", "\"increases\":null", StringComparison.Ordinal),
            _request.Replace("{\"abilityId\":\"ability\",\"amount\":2}", "null", StringComparison.Ordinal),
            _request.Replace("\"abilityId\":\"ability\"", "\"abilityId\":null", StringComparison.Ordinal),
            _request.Replace("\"abilityId\":\"ability\",", "", StringComparison.Ordinal),
            _request.Replace(",\"amount\":2", "", StringComparison.Ordinal),
            _request.Replace("\"amount\":2", "\"amount\":2.0", StringComparison.Ordinal),
            _request.Replace("\"amount\":2", "\"amount\":\"2\"", StringComparison.Ordinal),
            _request.Replace("\"amount\":2", "\"amount\":2147483648", StringComparison.Ordinal),
            _request.Replace("\"amount\":2", "\"amount\":2,\"amount\":2", StringComparison.Ordinal),
            _request.Replace("\"amount\":2", "\"amount\":2,\"extra\":1", StringComparison.Ordinal)
        ];

        foreach (var json in invalid)
        {
            Parse(json, out var parsed).Should().BeFalse(json);
            parsed.Should().BeNull();
        }
    }

    [TestMethod]
    public void LeavesSemanticChangesForReceiptFirstCoordination()
    {
        var json = _request.Replace("\"amount\":2", "\"amount\":0", StringComparison.Ordinal)
            .Replace("}]}",
                "},{\"abilityId\":\"ability\",\"amount\":1}]}",
                StringComparison.Ordinal);
        Parse(json, out var request).Should().BeTrue();
        request!.Increases.Select(increase => (increase.AbilityId, increase.Amount))
            .Should().Equal(("ability", 0), ("ability", 1));
    }

    [TestMethod]
    public void DoesNotTreatEmptyCollectionsOrStaleNumbersAsWireErrors()
    {
        var json = _request.Replace("\"expectedRevision\":12", "\"expectedRevision\":-1", StringComparison.Ordinal)
            .Replace("[{\"abilityId\":\"ability\",\"amount\":2}]", "[]", StringComparison.Ordinal);
        Parse(json, out var request).Should().BeTrue();
        request!.ExpectedRevision.Should().Be(-1);
        request.Increases.Should().BeEmpty();
    }

    private static bool Parse(string json, out FighterAbilityIncreaseEditRequest? request)
    {
        return FighterNumericEditParser.TryParse(Encoding.UTF8.GetBytes(json), out request);
    }
}

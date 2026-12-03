using System.Text;
using AwesomeAssertions;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterWieldEditParserTests
{
    private const string _request = """
        {"expectedRevision":12,
         "expectedContent":{"packId":"srd-5.2.1-f05","packVersion":"1.2.0","characterElementId":"srd521:character:default"},
         "operationId":"22222222-2222-4222-8222-222222222222",
         "weaponOwnedItemId":"item","handIds":["left","right"]}
        """;

    [TestMethod]
    public void ReadsRequiredNullableHandsAndPreservesRequestOrder()
    {
        Parse(_request, out var request).Should().BeTrue();
        request!.HandIds.Should().Equal("left", "right");
        Parse(_request.Replace("\"item\"", "null", StringComparison.Ordinal)
            .Replace("[\"left\",\"right\"]", "null", StringComparison.Ordinal), out request).Should().BeTrue();
        request!.WeaponOwnedItemId.Should().BeNull();
        request.HandIds.Should().BeNull();
    }

    [TestMethod]
    public void RejectsMalformedWireButLeavesSemanticValidationToCoordinator()
    {
        string[] invalid =
        [
            "null", "[]", "{",
            _request.Replace("\"expectedRevision\":12,", "", StringComparison.Ordinal),
            _request.Replace("\"expectedRevision\":12", "\"expectedRevision\":\"12\"", StringComparison.Ordinal),
            _request.Replace("\"expectedRevision\":12", "\"expectedRevision\":12,\"expectedRevision\":12", StringComparison.Ordinal),
            _request.Replace("\"weaponOwnedItemId\":\"item\",", "", StringComparison.Ordinal),
            _request.Replace(",\"handIds\":[\"left\",\"right\"]", "", StringComparison.Ordinal),
            _request.Replace("\"handIds\":[\"left\",\"right\"]", "\"handIds\":[null]", StringComparison.Ordinal),
            _request.Replace("\"packVersion\":\"1.2.0\"", "\"packVersion\":\"latest\"", StringComparison.Ordinal),
            _request.Replace("\"operationId\":\"22222222-2222-4222-8222-222222222222\"", "\"operationId\":null", StringComparison.Ordinal),
            _request.Replace("\"weaponOwnedItemId\":\"item\"", "\"weaponOwnedItemId\":\"item\",\"extra\":1", StringComparison.Ordinal)
        ];
        foreach (var json in invalid)
        {
            Parse(json, out var parsed).Should().BeFalse(json);
            parsed.Should().BeNull();
        }
        Parse(_request.Replace("[\"left\",\"right\"]", "[\"left\",\"left\"]", StringComparison.Ordinal),
            out var duplicate).Should().BeTrue();
        duplicate!.HandIds.Should().Equal("left", "left");
    }

    [TestMethod]
    public void ClearRequiresItsExactWireMember()
    {
        var clear = _request.Replace("\"weaponOwnedItemId\":\"item\",\"handIds\":[\"left\",\"right\"]",
            "\"ownedItemId\":\"item\"", StringComparison.Ordinal);
        FighterWieldEditParser.TryParseClear(Encoding.UTF8.GetBytes(clear), out var request).Should().BeTrue();
        request!.OwnedItemId.Should().Be("item");
        FighterWieldEditParser.TryParseClear(Encoding.UTF8.GetBytes(clear.Replace("\"ownedItemId\":\"item\"",
            "\"ownedItemId\":null", StringComparison.Ordinal)), out _).Should().BeFalse();
        FighterWieldEditParser.TryParseClear(Encoding.UTF8.GetBytes(_request), out _).Should().BeFalse();
    }

    private static bool Parse(string json, out FighterWieldEditRequest? request)
    {
        return FighterWieldEditParser.TryParse(Encoding.UTF8.GetBytes(json), out request);
    }
}

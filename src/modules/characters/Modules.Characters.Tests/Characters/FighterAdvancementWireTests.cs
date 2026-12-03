using System.Text.Json;
using System.Text.Json.Serialization;
using System.Reflection;
using System.Text;
using AwesomeAssertions;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterAdvancementWireTests
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true
    };

    private const string _request = """
        {"expectedRevision":12,
         "expectedContent":{"packId":"srd-5.2.1-f05","packVersion":"1.1.0","characterElementId":"srd521:character:default"},
         "operationId":"22222222-2222-4222-8222-222222222222",
         "entryId":"11111111-1111-4111-8111-111111111111",
         "targetClassLevel":5,
         "newGains":[{"classLevel":4,"method":"fixed"},{"classLevel":5,"method":"fixed"}]}
        """;

    [TestMethod]
    public void LevelEdit_RoundTripsRequiredPinAndExplicitFixedMethods()
    {
        var parsed = JsonSerializer.Deserialize<FighterAdvancementEditRequest>(_request, _options)!;
        parsed.ExpectedRevision.Should().Be(12);
        parsed.ExpectedContent.PackVersion.Should().Be("1.1.0");
        parsed.NewGains.Select(gain => (gain.ClassLevel, gain.Method)).Should().Equal(
            (4, FixedGainMethod.Fixed), (5, FixedGainMethod.Fixed));
        var serialized = JsonSerializer.Serialize(parsed, _options);
        JsonSerializer.Deserialize<FighterAdvancementEditRequest>(serialized, _options)!
            .Should().BeEquivalentTo(parsed);
    }

    [TestMethod]
    public void LevelEdit_RejectsMissingFieldsUnknownFieldsDuplicateFieldsAndNonFixedMethods()
    {
        string[] invalid =
        [
            _request.Replace("\"expectedRevision\":12,", "", StringComparison.Ordinal),
            _request.Replace("\"targetClassLevel\":5,", "", StringComparison.Ordinal),
            _request.Replace("\"newGains\":", "\"unexpected\":1,\"newGains\":", StringComparison.Ordinal),
            _request.Replace("\"expectedRevision\":12,", "\"expectedRevision\":12,\"expectedRevision\":12,", StringComparison.Ordinal),
            _request.Replace("\"method\":\"fixed\"", "\"method\":0", StringComparison.Ordinal),
            _request.Replace("\"method\":\"fixed\"", "\"method\":\"starting\"", StringComparison.Ordinal),
            _request.Replace("\"method\":\"fixed\"", "\"method\":\"Fixed\"", StringComparison.Ordinal),
            _request.Replace("\"method\":\"fixed\"", "\"method\":null", StringComparison.Ordinal),
            _request.Replace(",\"method\":\"fixed\"", "", StringComparison.Ordinal)
        ];
        foreach (var json in invalid)
        {
            Action deserialize = () => JsonSerializer.Deserialize<FighterAdvancementEditRequest>(json, _options);
            deserialize.Should().Throw<JsonException>();
        }
    }

    [TestMethod]
    public void CommandMappingLeavesSemanticConflictsForReceiptFirstCoordination()
    {
        var parsed = JsonSerializer.Deserialize<FighterAdvancementEditRequest>(_request, _options)! with
        {
            EntryId = Guid.Empty,
            TargetClassLevel = 21,
            NewGains = [new(2, FixedGainMethod.Fixed), new(2, FixedGainMethod.Fixed)]
        };
        var mapper = typeof(FighterAdvancementEditRequest).GetMethod("TryCreateCommand",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        object?[] arguments = [null];
        mapper.Invoke(parsed, arguments).Should().Be(true);
        var command = arguments[0].Should().BeOfType<FighterLevelCommand>().Subject;
        command.EntryId.Should().BeEmpty();
        command.TargetClassLevel.Should().Be(21);
        command.NewGains.Select(gain => gain.ClassLevel).Should().Equal(2, 2);
    }

    [TestMethod]
    public void StrictLevelParserRejectsMalformedWireButDefersSemanticChecks()
    {
        string[] invalid =
        [
            "null", "[]", "{",
            _request.Replace("\"expectedRevision\":12", "\"expectedRevision\":\"12\"", StringComparison.Ordinal),
            _request.Replace("\"expectedRevision\":12", "\"expectedRevision\":12.0", StringComparison.Ordinal),
            _request.Replace("\"expectedRevision\":12", "\"ExpectedRevision\":12", StringComparison.Ordinal),
            _request.Replace("\"expectedRevision\":12", "\"expectedRevision\":12,\"expectedRevision\":12", StringComparison.Ordinal),
            _request.Replace("\"expectedContent\":{", "\"expectedContent\":null,\"other\":{", StringComparison.Ordinal),
            _request.Replace("\"packId\":\"srd-5.2.1-f05\"", "\"packId\":null", StringComparison.Ordinal),
            _request.Replace("\"packVersion\":\"1.1.0\"", "\"packVersion\":\"latest\"", StringComparison.Ordinal),
            _request.Replace("\"packId\":\"srd-5.2.1-f05\"", "\"packId\":\"srd-5.2.1-f05\",\"extra\":1", StringComparison.Ordinal),
            _request.Replace("\"targetClassLevel\":5", "\"targetClassLevel\":\"5\"", StringComparison.Ordinal),
            _request.Replace("\"entryId\":\"11111111-1111-4111-8111-111111111111\"", "\"entryId\":null", StringComparison.Ordinal),
            _request.Replace("\"newGains\":[", "\"newGains\":[null,", StringComparison.Ordinal),
            _request.Replace("\"newGains\":[", "\"newGains\":null,\"other\":[", StringComparison.Ordinal),
            _request.Replace("\"classLevel\":4", "\"classLevel\":4.0", StringComparison.Ordinal),
            _request.Replace("\"classLevel\":4", "\"classLevel\":2147483648", StringComparison.Ordinal),
            _request.Replace("\"method\":\"fixed\"", "\"method\":\"Fixed\"", StringComparison.Ordinal),
            _request.Replace("\"method\":\"fixed\"", "\"method\":\"starting\"", StringComparison.Ordinal),
            _request.Replace("\"method\":\"fixed\"", "\"method\":0", StringComparison.Ordinal)
        ];
        foreach (var json in invalid)
        {
            FighterLevelEditParser.TryParse(Encoding.UTF8.GetBytes(json), out var parsed).Should().BeFalse(json);
            parsed.Should().BeNull();
        }

        var semanticInvalid = _request.Replace("\"expectedRevision\":12", "\"expectedRevision\":-1", StringComparison.Ordinal)
            .Replace("\"targetClassLevel\":5", "\"targetClassLevel\":21", StringComparison.Ordinal)
            .Replace("\"classLevel\":5", "\"classLevel\":4", StringComparison.Ordinal);
        FighterLevelEditParser.TryParse(Encoding.UTF8.GetBytes(semanticInvalid), out var request).Should().BeTrue();
        request!.ExpectedRevision.Should().Be(-1);
        request.TargetClassLevel.Should().Be(21);
        request.NewGains.Select(gain => gain.ClassLevel).Should().Equal(4, 4);
    }
}

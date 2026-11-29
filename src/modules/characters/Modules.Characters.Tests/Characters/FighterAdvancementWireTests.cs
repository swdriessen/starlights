using System.Text.Json;
using System.Text.Json.Serialization;
using System.Reflection;
using AwesomeAssertions;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterAdvancementWireTests
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true
    };

    private const string Request = """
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
        var parsed = JsonSerializer.Deserialize<FighterAdvancementEditRequest>(Request, Options)!;
        parsed.ExpectedRevision.Should().Be(12);
        parsed.ExpectedContent.PackVersion.Should().Be("1.1.0");
        parsed.NewGains.Select(gain => (gain.ClassLevel, gain.Method)).Should().Equal(
            (4, FixedGainMethod.Fixed), (5, FixedGainMethod.Fixed));
        var serialized = JsonSerializer.Serialize(parsed, Options);
        JsonSerializer.Deserialize<FighterAdvancementEditRequest>(serialized, Options)!
            .Should().BeEquivalentTo(parsed);
    }

    [TestMethod]
    public void LevelEdit_RejectsMissingFieldsUnknownFieldsDuplicateFieldsAndNonFixedMethods()
    {
        string[] invalid =
        [
            Request.Replace("\"expectedRevision\":12,", "", StringComparison.Ordinal),
            Request.Replace("\"targetClassLevel\":5,", "", StringComparison.Ordinal),
            Request.Replace("\"newGains\":", "\"unexpected\":1,\"newGains\":", StringComparison.Ordinal),
            Request.Replace("\"expectedRevision\":12,", "\"expectedRevision\":12,\"expectedRevision\":12,", StringComparison.Ordinal),
            Request.Replace("\"method\":\"fixed\"", "\"method\":0", StringComparison.Ordinal),
            Request.Replace("\"method\":\"fixed\"", "\"method\":\"starting\"", StringComparison.Ordinal),
            Request.Replace("\"method\":\"fixed\"", "\"method\":\"Fixed\"", StringComparison.Ordinal),
            Request.Replace("\"method\":\"fixed\"", "\"method\":null", StringComparison.Ordinal),
            Request.Replace(",\"method\":\"fixed\"", "", StringComparison.Ordinal)
        ];
        foreach (var json in invalid)
        {
            Action deserialize = () => JsonSerializer.Deserialize<FighterAdvancementEditRequest>(json, Options);
            deserialize.Should().Throw<JsonException>();
        }
    }

    [TestMethod]
    public void CommandMappingLeavesSemanticConflictsForReceiptFirstCoordination()
    {
        var parsed = JsonSerializer.Deserialize<FighterAdvancementEditRequest>(Request, Options)! with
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
}

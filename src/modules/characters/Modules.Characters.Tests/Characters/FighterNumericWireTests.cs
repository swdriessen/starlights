using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using AwesomeAssertions;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterNumericWireTests
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.Strict
    };

    private const string Request = """
        {"expectedRevision":12,
         "expectedContent":{"packId":"srd-5.2.1-f05","packVersion":"1.1.0","characterElementId":"srd521:character:default"},
         "operationId":"22222222-2222-4222-8222-222222222222",
         "selectionId":"opaque-selection","featId":"srd521:general-feat:ability-score-improvement",
         "childDecisionId":"ability-increase",
         "increases":[{"abilityId":"srd521:ability:constitution","amount":2}]}
        """;

    [TestMethod]
    public void NumericRequestRoundTripsWithRealAbilityIdAndIntegerAmount()
    {
        var parsed = JsonSerializer.Deserialize<FighterAbilityIncreaseEditRequest>(Request, Options)!;
        parsed.Increases.Should().ContainSingle()
            .Which.Should().Be(new FighterAbilityIncreaseRequest("srd521:ability:constitution", 2));
        JsonSerializer.Deserialize<FighterAbilityIncreaseEditRequest>(JsonSerializer.Serialize(parsed, Options), Options)!
            .Should().BeEquivalentTo(parsed);
    }

    [TestMethod]
    public void NumericRequestRejectsMissingDuplicateUnknownAndNonIntegerWireFields()
    {
        string[] invalid =
        [
            Request.Replace("\"selectionId\":\"opaque-selection\",", "", StringComparison.Ordinal),
            Request.Replace("\"childDecisionId\":\"ability-increase\",", "", StringComparison.Ordinal),
            Request.Replace(",\"amount\":2", "", StringComparison.Ordinal),
            Request.Replace("\"amount\":2", "\"amount\":\"2\"", StringComparison.Ordinal),
            Request.Replace("\"amount\":2", "\"amount\":2,\"amount\":2", StringComparison.Ordinal),
            Request.Replace("\"amount\":2", "\"amount\":2,\"extra\":1", StringComparison.Ordinal)
        ];
        foreach (var json in invalid)
        {
            Action deserialize = () => JsonSerializer.Deserialize<FighterAbilityIncreaseEditRequest>(json, Options);
            deserialize.Should().Throw<JsonException>();
        }
    }

    [TestMethod]
    public void NumericCommandMappingPreservesChangedPayloadForReceiptComparison()
    {
        var parsed = JsonSerializer.Deserialize<FighterAbilityIncreaseEditRequest>(Request, Options)! with
        {
            Increases = [new("srd521:ability:constitution", 1), new("srd521:ability:constitution", 1)]
        };
        var mapper = typeof(FighterAbilityIncreaseEditRequest).GetMethod("TryCreateCommand",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        object?[] arguments = [null];
        mapper.Invoke(parsed, arguments).Should().Be(true);
        var command = arguments[0].Should().BeOfType<FighterAbilityIncreaseCommand>().Subject;
        command.Increases.Select(increase => increase.AbilityElementId)
            .Should().Equal("srd521:ability:constitution", "srd521:ability:constitution");
    }
}

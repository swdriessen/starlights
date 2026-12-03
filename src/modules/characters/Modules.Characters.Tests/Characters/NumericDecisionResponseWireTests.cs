using System.Text.Json;
using System.Text.Json.Serialization;
using AwesomeAssertions;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Endpoints.Advancement;
using static Starlights.RuleSets.DND5E5.Endpoints.Advancement.DndNumericDecisionResponse;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class NumericDecisionResponseWireTests
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.Strict
    };

    [TestMethod]
    public void RequiredNullableMembersAndNumericEnumStringsRoundTrip()
    {
        var reasons = new CharacterReasonResponse[]
        {
            new("feat.dependencies-unavailable", "The required mechanics are unavailable.",
                new("element", "example:feat", null), [])
        };
        var decision = new DndNumericDecisionResponse(
            "opaque-selection",
            new(Guid.Parse("11111111-1111-4111-8111-111111111111"), ["fighter", "class-level:4"], "advancement"),
            "example:feat", "opaque-answer", "ability-increase", ParentRelationshipState.Replaced,
            null, new(SupportState.Unsupported, reasons), new(AvailabilityState.Unavailable, reasons),
            [new("example:ability", "Example")], [new(1, 2)], 20,
            DecisionState.Inactive, reasons, new([new("example:ability", 2, null, null, "opaque-answer")]));
        var json = JsonSerializer.Serialize(decision, _options);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        root.GetProperty("parentRelationship").GetString().Should().Be("replaced");
        root.GetProperty("parentEligibility").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("implementationSupport").GetProperty("state").GetString().Should().Be("unsupported");
        root.GetProperty("availability").GetProperty("state").GetString().Should().Be("unavailable");
        root.GetProperty("state").GetString().Should().Be("inactive");
        var increase = root.GetProperty("intent").GetProperty("increases")[0];
        increase.GetProperty("applied").ValueKind.Should().Be(JsonValueKind.Null);
        increase.GetProperty("suppressed").ValueKind.Should().Be(JsonValueKind.Null);
        JsonSerializer.Deserialize<DndNumericDecisionResponse>(json, _options).Should().BeEquivalentTo(decision);
        Action absentNullable = () => JsonSerializer.Deserialize<DndNumericDecisionResponse>(
            json.Replace("\"parentEligibility\":null,", "", StringComparison.Ordinal), _options);
        absentNullable.Should().Throw<JsonException>();
        Action numericEnum = () => JsonSerializer.Deserialize<DndNumericDecisionResponse>(
            json.Replace("\"state\":\"unsupported\"", "\"state\":1", StringComparison.Ordinal), _options);
        numericEnum.Should().Throw<JsonException>();
        Action unknownEnum = () => JsonSerializer.Deserialize<DndNumericDecisionResponse>(
            json.Replace("\"state\":\"inactive\"", "\"state\":\"unknown\"", StringComparison.Ordinal), _options);
        unknownEnum.Should().Throw<JsonException>();
    }
}

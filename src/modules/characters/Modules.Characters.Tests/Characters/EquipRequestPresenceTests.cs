using AwesomeAssertions;
using System.Text.Json;
using Starlights.Modules.Characters.Endpoints.Building;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class EquipRequestPresenceTests
{
    [TestMethod]
    public void WeaponIdMustBePresentAndExplicitNullClears()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        const string omitted = """{"expectedRevision":1,"operationId":"00000000-0000-0000-0000-000000000001","armorId":null}""";
        const string clear = """{"expectedRevision":1,"operationId":"00000000-0000-0000-0000-000000000001","armorId":null,"weaponId":null}""";
        Action readOmitted = () => JsonSerializer.Deserialize<EquipCharacterRequest>(omitted, options);
        readOmitted.Should().Throw<JsonException>();
        JsonSerializer.Deserialize<EquipCharacterRequest>(clear, options)!.WeaponId.Should().BeNull();
    }
}

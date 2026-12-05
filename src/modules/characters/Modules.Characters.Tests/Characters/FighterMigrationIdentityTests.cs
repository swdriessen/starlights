using AwesomeAssertions;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class FighterMigrationIdentityTests
{
    [TestMethod]
    public void Identity_UsesApprovedUuidV5NamesAndIsStable()
    {
        var character = Guid.Parse("12345678-1234-5678-9abc-def012345678");

        var identity = FighterMigrationIdentity.ForCharacter(character);

        identity.EntryId.Should().Be(Guid.Parse("2d078775-ac01-5fd2-b050-2c9b5f2f080b"));
        identity.BaselineId.Should().Be(Guid.Parse("847dcb39-5241-569a-87bc-b9fd8d915986"));
        FighterMigrationIdentity.ForCharacter(character).Should().Be(identity);
        FighterMigrationIdentity.ForCharacter(Guid.NewGuid()).EntryId.Should().NotBe(identity.EntryId);
    }

    [TestMethod]
    public void Identity_RejectsEmptyCharacterId()
    {
        var create = () => FighterMigrationIdentity.ForCharacter(Guid.Empty);

        create.Should().Throw<ArgumentException>();
    }
}

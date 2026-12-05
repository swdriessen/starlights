using AwesomeAssertions;
using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class CharacterCompositionValidationContextTests
{
    [TestMethod]
    [DataRow("character")]
    [DataRow("owner")]
    [DataRow("revision")]
    [DataRow("digest")]
    public void PersistedContext_RejectsInvalidTrustedMetadata(string fault)
    {
        // arrange
        var binding = new CharacterContentBinding("pack", "1.0.0", "root");

        // act
        Action create = () => CharacterCompositionValidationContext.Persisted(
            fault == "character" ? Guid.Empty : Guid.NewGuid(),
            fault == "owner" ? Guid.Empty : Guid.NewGuid(), "TEST", binding,
            fault == "revision" ? -1 : 0, fault == "digest" ? "" : new string('A', 64));

        // assert
        create.Should().Throw<CompositionContentValidatorConfigurationException>();
    }

    [TestMethod]
    public void TentativeContext_UsesOnlyCheckedAcceptanceRevision_AndCannotDefaultItsOperation()
    {
        // arrange
        var binding = new CharacterContentBinding("pack", "1.0.0", "root");
        var acceptance = EditAcceptanceCandidate.Create(Guid.NewGuid(), 7);

        // act
        var tentative = CharacterCompositionValidationContext.Tentative(Guid.NewGuid(), Guid.NewGuid(),
            "TEST", binding, new string('A', 64), acceptance, true);
        Action missing = () => CharacterCompositionValidationContext.Tentative(Guid.NewGuid(), Guid.NewGuid(),
            "TEST", binding, new string('A', 64), null!, false);

        // assert
        tentative.Acceptance.Should().BeSameAs(acceptance);
        tentative.Revision.Should().Be(8);
        tentative.IsMigrationCandidate.Should().BeTrue();
        missing.Should().Throw<ArgumentNullException>();
    }
}

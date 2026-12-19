using System.Text.Json;
using AwesomeAssertions;
using Moq;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Domain;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Integration.Harness.Tests;

[TestClass]
public sealed class FighterRetirementReconstitutionTests
{
    [TestMethod]
    public void ReconstitutionRejectsRetiredPackBeforeCapabilityResolution()
    {
        // arrange
        var id = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var json = JsonSerializer.Serialize(new CharacterComposition(new BuildPart("awaiting-choices"), BuildFacts.Empty));
        var state = new CharacterReconstitution.SavedState("Test", "DND5E5", true, json,
            "srd-5.2.1-f05", "99.0.0", "other:character", null, 12L, "ready", null, null, null, null, id, owner);
        var resolver = new Mock<IPersistedCompositionContentValidatorResolver>(MockBehavior.Strict);

        // act
        Action reconstitute = () => CharacterReconstitution.Reconstitute(
            state, new CharacterId(id), owner, new Ruleset(), resolver.Object);

        // assert
        reconstitute.Should().Throw<InvalidSavedBuildCompositionException>();
        state.Composition.Should().Be(json);
        state.Revision.Should().Be(12L);
        resolver.VerifyNoOtherCalls();
    }
}

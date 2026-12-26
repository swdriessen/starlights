using System.Text.Json;
using AwesomeAssertions;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.Modules.Characters.Tests.Characters;

[TestClass]
public sealed class AuthoredWeaponFingerprintTests
{
    [TestMethod]
    public void CandidateClaimMatchesCanonicalOperationAndDistinguishesForgedNoOp()
    {
        var id = Guid.NewGuid();
        var binding = new CharacterContentBinding(
            "srd-5.2.1-fighter-authored", "1.8.0", "srd521:character:authored-fighter");
        var intended = new WeaponAllocationFacts(1, [new("bow", "ranged", ["right-hand", "left-hand"])]);
        var canonical = new WeaponAllocationFacts(1, [new("bow", "ranged", ["left-hand", "right-hand"])]);
        var empty = new WeaponAllocationFacts(1, []);
        var kind = AuthoredAdvancementCapabilityProvider.WeaponOperationKind;
        var fingerprint = CharacterOperationFingerprint.Create(id, kind, binding, 3, intended);
        CharacterOperationFingerprint.Create(id, kind, binding, 3, JsonSerializer.SerializeToElement(canonical))
            .Should().Be(fingerprint);
        CharacterOperationFingerprint.Create(id, kind, binding, 3, JsonSerializer.SerializeToElement(empty))
            .Should().NotBe(fingerprint);
        CharacterOperationFingerprint.Create(id, kind, binding, 4, JsonSerializer.SerializeToElement(canonical))
            .Should().NotBe(fingerprint);
    }
}

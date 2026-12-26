using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.Modules.Characters.Integration.Tests;

/// <summary>Retired identities used only by historical migration fixture source.</summary>
internal static class LegacyF05FixtureBindings
{
    internal static readonly CharacterCapabilityKey Key = Create("1.0.0");
    internal static readonly CharacterCapabilityKey SuccessorKey = Create("1.1.0");
    internal static readonly CharacterCapabilityKey WeaponKey = Create("1.2.0");
    internal static readonly CharacterCapabilityKey FighterSuccessorKey = Create("1.3.0");
    internal const string FighterSuccessorResourceName =
        "Starlights.RuleSets.DND5E5.Content.srd-5.2.1-f05-1.3.0.json";

    private static CharacterCapabilityKey Create(string version)
    {
        return new("DND5E5", "srd-5.2.1-f05", version, "srd521:character:default",
            "character-advancement", 1);
    }
}

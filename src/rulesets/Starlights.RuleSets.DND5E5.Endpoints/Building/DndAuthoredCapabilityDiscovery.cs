using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Endpoints.Building;
using Starlights.RuleSets.DND5E5.Building;

namespace Starlights.RuleSets.DND5E5.Endpoints.Building;

/// <summary>Discovers the public authored contract only for an independently trusted exact binding.</summary>
internal sealed class DndAuthoredCapabilityDiscovery(
    CharacterRulesets rulesets, IPersistedCompositionContentValidatorResolver validators,
    CharacterContentCatalog catalog) : ICharacterCapabilityDiscovery
{
    internal const string CapabilityId = "dnd5e5.authored-advancement";
    internal const string NumericFeatCapabilityId = "dnd5e5.numeric-feat-decisions";
    internal const string WeaponCapabilityId = "dnd5e5.authored-wield";

    public IReadOnlyList<CharacterPublicCapability> Discover(CharacterEditState state)
    {
        var provider = Resolve(state);
        return provider is null ? []
            : provider.SupportsWeaponAllocations
                ? [new(CapabilityId, 1), new(NumericFeatCapabilityId, 1), new(WeaponCapabilityId, 1)]
            : provider.SupportsNumericFeatDecisions
                ? [new(CapabilityId, 1), new(NumericFeatCapabilityId, 1)]
                : [new(CapabilityId, 1)];
    }

    internal AuthoredAdvancementCapabilityProvider? Resolve(CharacterEditState state)
    {
        var build = state.Character.Build
            ?? throw new InvalidOperationException("Capability discovery requires an initialized Character build.");
        if (build.RulesetId != "DND5E5")
        {
            return null;
        }

        var ruleset = rulesets.GetRequired(build.RulesetId);
        var key = (ruleset as IRequiredOperationEvidenceValidation)
            ?.RequiredOperationEvidenceValidatorFor(build.Content);
        if (key is null)
        {
            return null;
        }
        if (ruleset is not IRequiredCompositionContentValidation policy
            || policy.RequiredValidatorFor(build.Content) != key
            || policy.RequiredValidatorKeys.Count(item => item == key) != 1
            || (ruleset as IRequiredContextualCompositionContentValidation)
                ?.RequiredContextualValidatorFor(build.Content) != key
            || validators.ResolveRequired(key, ruleset.CompositionType) is not AuthoredAdvancementCapabilityProvider provider
            || provider.Key != key || provider.Content != build.Content
            || !StringComparer.Ordinal.Equals(provider.ExpectedRawPackSha256, provider.ValidatedRawPackSha256)
            || !StringComparer.Ordinal.Equals(provider.ExpectedRawPackSha256,
                catalog.GetContentPackDocument(build.Content).RawPackSha256))
        {
            throw new CompositionContentValidatorConfigurationException(
                "The authored discovery binding does not match its trusted provider.");
        }

        return provider;
    }
}

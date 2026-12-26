using Starlights.Modules.Characters.Building;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Application.Content;

// Catalog bytes are checked against host-declared digests; they never create trust.
internal sealed class AuthoredCapabilityProviderFactory(
    AuthoredCapabilityManifest manifest, CharacterContentCatalog catalog,
    IRulesetContentInterpreter<ContentPack> interpreter, CharacterRulesets rulesets,
    DndMechanicRegistry mechanics)
{
    internal (IReadOnlyList<CapabilityAdvertisement> Advertisements, IReadOnlyList<ICharacterCapabilityProvider> Providers) Create()
    {
        if (rulesets.GetRequired("DND5E5") is not Ruleset policy)
        {
            throw new InvalidOperationException("The authored provider requires the configured D&D Ruleset policy.");
        }
        var advertisements = new List<CapabilityAdvertisement>();
        var providers = new List<ICharacterCapabilityProvider>();
        foreach (var binding in manifest.Bindings)
        {
            var document = catalog.GetContentPackDocument(binding.Key.Content);
            if (document.RulesetId != binding.Key.RulesetId || document.Id != binding.Key.PackId
                || document.Version != binding.Key.PackVersion
                || !StringComparer.Ordinal.Equals(document.RawPackSha256, binding.ExpectedRawPackSha256)
                || !document.Elements.TryGetValue(binding.Key.CharacterElementId, out var root) || root.Type != "character")
            {
                throw new InvalidOperationException("The authored catalog document conflicts with its trusted exact binding.");
            }
            var provider = new AuthoredAdvancementCapabilityProvider(binding.Key, binding.ExpectedRawPackSha256,
                interpreter.Interpret(document), policy, mechanics);
            advertisements.Add(new(binding.Key, binding.ExpectedRawPackSha256,
                binding.InterpreterType, binding.CompositionType, binding.AdapterId));
            providers.Add(provider);
        }
        return (Array.AsReadOnly(advertisements.ToArray()), Array.AsReadOnly(providers.ToArray()));
    }
}

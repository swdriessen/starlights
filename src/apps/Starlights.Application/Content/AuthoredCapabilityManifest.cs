using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Building;
using Starlights.RuleSets.DND5E5.Content;
using Starlights.RuleSets.DND5E5.Rules;
using Starlights.RuleSets.Core.Content;

namespace Starlights.Application.Content;

// Registered independently of the manifest so omission cannot self-authorize.
internal sealed class RequiredAuthoredCapabilityKeys
{
    internal RequiredAuthoredCapabilityKeys(IEnumerable<CharacterCapabilityKey> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        Keys = Array.AsReadOnly(keys.ToArray());
    }

    internal IReadOnlyList<CharacterCapabilityKey> Keys { get; }
}

internal sealed class AuthoredCapabilityDeclarations
{
    internal AuthoredCapabilityDeclarations(IEnumerable<RequiredCapabilityDescriptor> bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        Bindings = Array.AsReadOnly(bindings.ToArray());
    }

    internal IReadOnlyList<RequiredCapabilityDescriptor> Bindings { get; }
}

// Host-owned trust declarations, never populated from the content catalog.
internal sealed class AuthoredCapabilityManifest
{
    internal AuthoredCapabilityManifest(
        IEnumerable<CharacterCapabilityKey> requiredKeys,
        IEnumerable<RequiredCapabilityDescriptor> bindings,
        ContentPackReader reader,
        IRulesetContentInterpreter<ContentPack> interpreter)
    {
        ArgumentNullException.ThrowIfNull(requiredKeys);
        ArgumentNullException.ThrowIfNull(bindings);
        var required = requiredKeys.ToArray();
        var declared = bindings.ToArray();
        if (required.Any(key => key is null)
            || required.Distinct().Count() != required.Length
            || declared.Any(binding => binding is null || binding.Key is null)
            || declared.Select(binding => binding.Key).Distinct().Count() != declared.Length
            || !required.ToHashSet().SetEquals(declared.Select(binding => binding.Key)))
        {
            throw new InvalidOperationException("The authored required-key inventory does not match the manifest.");
        }

        // Validate exact key shape and content uniqueness before interpreting any resource.
        _ = new AuthoredCapabilityKeys(required);
        foreach (var binding in declared)
        {
            if (string.IsNullOrWhiteSpace(binding.ResourceName) || binding.ResourceAssembly is null
                || binding.ResourceAssembly.GetManifestResourceInfo(binding.ResourceName) is null
                || binding.ExpectedRawPackSha256 is not { Length: 64 }
                || binding.ExpectedRawPackSha256.Any(character => !Uri.IsHexDigit(character))
                || binding.InterpreterType != typeof(ContentPackInterpreter)
                || binding.CompositionType != typeof(CharacterComposition)
                || binding.ProviderType != typeof(AuthoredAdvancementCapabilityProvider)
                || binding.AdapterId != AuthoredAdvancementCapabilityProvider.AuthoredAdapterId)
            {
                throw new InvalidOperationException("An authored capability manifest entry has invalid trusted metadata.");
            }
        }
        if (declared.GroupBy(binding => (binding.Key.PackId, binding.Key.PackVersion))
            .Any(group => group.Select(binding => (binding.ResourceAssembly, binding.ResourceName,
                binding.ExpectedRawPackSha256)).Distinct().Count() != 1))
        {
            throw new InvalidOperationException("One exact content pack cannot have conflicting trusted resources.");
        }

        var numeric = new List<CharacterContentBinding>();
        var weapons = new List<CharacterContentBinding>();
        foreach (var binding in declared)
        {
            using var stream = binding.ResourceAssembly.GetManifestResourceStream(binding.ResourceName)
                ?? throw new InvalidOperationException("The trusted authored resource is missing.");
            var document = reader.Read(stream);
            if (document.RulesetId != binding.Key.RulesetId
                || document.Id != binding.Key.PackId || document.Version != binding.Key.PackVersion
                || document.RawPackSha256 != binding.ExpectedRawPackSha256
                || !document.Elements.TryGetValue(binding.Key.CharacterElementId, out var root)
                || root.Type != "character" || interpreter.GetType() != binding.InterpreterType)
            {
                throw new InvalidOperationException("The trusted authored resource does not match its exact binding.");
            }

            var capabilities = AuthoredContentCapabilities.Derive(interpreter.Interpret(document), binding.Key.Content);
            if (capabilities.NumericFeats)
            {
                numeric.Add(binding.Key.Content);
            }
            if (capabilities.WeaponAllocations)
            {
                weapons.Add(binding.Key.Content);
            }
        }

        var keys = new AuthoredCapabilityKeys(required, numeric, weapons);
        // The retired pack cannot be reintroduced through authored declarations.
        _ = new Ruleset(keys);
        Keys = keys;
        Bindings = Array.AsReadOnly(declared);
    }

    internal AuthoredCapabilityKeys Keys { get; }
    internal IReadOnlyList<RequiredCapabilityDescriptor> Bindings { get; }
}

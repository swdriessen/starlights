using Starlights.Modules.Characters.Domain.Building;

namespace Starlights.Application.Content;

/// <summary>Independently declares a capability for one exact content binding.</summary>
internal sealed record CapabilityAdvertisement(
    CharacterCapabilityKey Key,
    string ExpectedRawPackSha256,
    Type InterpreterType,
    Type CompositionType,
    string AdapterId);

/// <summary>Declares a host-required capability and its independently verifiable resource identity.</summary>
internal sealed record RequiredCapabilityDescriptor(
    CharacterCapabilityKey Key,
    string ResourceName,
    System.Reflection.Assembly ResourceAssembly,
    string ExpectedRawPackSha256,
    Type InterpreterType,
    Type CompositionType,
    Type ProviderType,
    string AdapterId);

/// <summary>
/// Immutable exact-key pairing of independent capability advertisements and providers.
/// </summary>
internal sealed class CharacterCapabilityRegistry : IPersistedCompositionContentValidatorResolver,
    ICharacterCompositionReconcilerResolver
{
    private readonly IReadOnlyDictionary<CharacterCapabilityKey, ICharacterCapabilityProvider> _providers;

    public CharacterCapabilityRegistry(
        IEnumerable<CapabilityAdvertisement> advertisements,
        IEnumerable<ICharacterCapabilityProvider> providers)
    {
        var advertisementByKey = new Dictionary<CharacterCapabilityKey, CapabilityAdvertisement>();
        foreach (var advertisement in advertisements)
        {
            if (!advertisementByKey.TryAdd(advertisement.Key, advertisement))
            {
                throw Invalid("A capability key is advertised more than once.");
            }
        }

        var providerByKey = new Dictionary<CharacterCapabilityKey, ICharacterCapabilityProvider>();
        foreach (var provider in providers)
        {
            if (!providerByKey.TryAdd(provider.Key, provider))
            {
                throw Invalid("A capability key has more than one provider.");
            }
        }

        if (advertisementByKey.Count != providerByKey.Count)
        {
            throw Invalid("Every capability advertisement and provider must have one exact counterpart.");
        }

        foreach (var (key, advertisement) in advertisementByKey)
        {
            if (!providerByKey.TryGetValue(key, out var provider))
            {
                throw Invalid("An advertised capability provider is missing.");
            }

            if (!StringComparer.Ordinal.Equals(advertisement.ExpectedRawPackSha256, provider.ExpectedRawPackSha256)
                || advertisement.InterpreterType != provider.InterpreterType
                || advertisement.CompositionType != provider.CompositionType
                || !StringComparer.Ordinal.Equals(advertisement.AdapterId, provider.AdapterId)
                || !StringComparer.Ordinal.Equals(provider.Reconciler.RulesetId, key.RulesetId)
                || provider.Reconciler.Content != key.Content)
            {
                throw Invalid("A capability advertisement and provider have mismatched metadata.");
            }
        }

        _providers = new System.Collections.ObjectModel.ReadOnlyDictionary<CharacterCapabilityKey,
            ICharacterCapabilityProvider>(providerByKey);
    }

    public IReadOnlyCollection<CharacterCapabilityKey> Keys => _providers.Keys.ToArray();

    public bool TryResolve(CharacterCapabilityKey key, out ICharacterCapabilityProvider? provider)
    {
        return _providers.TryGetValue(key, out provider);
    }

    public ICharacterCapabilityProvider GetRequired(CharacterCapabilityKey key)
    {
        return _providers.TryGetValue(key, out var provider)
            ? provider
            : throw Invalid("The required capability provider is unavailable.");
    }

    public ICharacterCompositionReconciler? Resolve(string rulesetId, CharacterContentBinding content, Type compositionType)
    {
        var matches = _providers.Values.Where(provider =>
            provider.Key.RulesetId == rulesetId && provider.Key.Content == content).ToArray();
        if (matches.Length > 1 || matches.Any(provider => provider.CompositionType != compositionType))
        {
            throw Invalid("The exact binding has an ambiguous or incompatible composition reconciler.");
        }

        return matches.SingleOrDefault()?.Reconciler;
    }

    public IPersistedCompositionContentValidator ResolveRequired(
        CharacterCapabilityKey key,
        Type expectedCompositionType)
    {
        if (!_providers.TryGetValue(key, out var provider))
        {
            throw new CompositionContentValidatorConfigurationException(
                "The required persisted-composition validator is unavailable.");
        }

        if (provider is not IPersistedCompositionContentValidator validator
            || !ReferenceEquals(provider, validator)
            || validator.Key != key
            || validator.CompositionType != expectedCompositionType
            || string.IsNullOrWhiteSpace(validator.ExpectedRawPackSha256)
            || !StringComparer.Ordinal.Equals(
                validator.ValidatedRawPackSha256,
                validator.ExpectedRawPackSha256))
        {
            throw new CompositionContentValidatorConfigurationException(
                "The registered capability provider does not expose a digest-verified validator for this composition.");
        }

        return validator;
    }

    private static InvalidOperationException Invalid(string message)
    {
        return new(message);
    }
}

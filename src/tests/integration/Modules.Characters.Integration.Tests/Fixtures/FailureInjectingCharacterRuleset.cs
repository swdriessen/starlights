using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Rules;

namespace Modules.Characters.Integration.Tests.Fixtures;

internal sealed class FailureInjectingCharacterRuleset : ICharacterRuleset,
    IContentBoundCharacterCompositionValidator, IRequiredCompositionContentValidation,
    IPersistedCharacterCompositionDecoder, IRequiredContextualCompositionContentValidation
{
    private readonly ICharacterRuleset _inner;
    private int _validationFailureKind;
    private int _decoderFailureKind;
    private int _persistedDecodeCount;

    public FailureInjectingCharacterRuleset() : this(new Ruleset())
    {
    }

    public FailureInjectingCharacterRuleset(ICharacterRuleset inner)
    {
        _inner = inner;
    }

    public string Id => _inner.Id;

    public Type CompositionType => _inner.CompositionType;

    public int PersistedDecodeCount => Volatile.Read(ref _persistedDecodeCount);

    public IReadOnlyList<CharacterCapabilityKey> RequiredValidatorKeys =>
        _inner is IRequiredCompositionContentValidation policy ? policy.RequiredValidatorKeys : [];

    public CharacterCapabilityKey? RequiredValidatorFor(CharacterContentBinding content)
    {
        return _inner is IRequiredCompositionContentValidation policy
            ? policy.RequiredValidatorFor(content)
            : null;
    }

    public CharacterCapabilityKey? RequiredContextualValidatorFor(CharacterContentBinding content)
    {
        return _inner is IRequiredContextualCompositionContentValidation policy
            ? policy.RequiredContextualValidatorFor(content)
            : null;
    }

    public ICharacterComposition Initialize(CharacterContentBinding content)
    {
        return _inner.Initialize(content);
    }

    public void ThrowArgumentException()
    {
        Volatile.Write(ref _validationFailureKind, 1);
    }

    public void ThrowInvalidOperationException()
    {
        Volatile.Write(ref _validationFailureKind, 2);
    }

    public void ThrowDecoderArgumentException()
    {
        Volatile.Write(ref _decoderFailureKind, 1);
    }

    public void ThrowDecoderInvalidOperationException()
    {
        Volatile.Write(ref _decoderFailureKind, 2);
    }

    public void ReturnNullFromDecoder()
    {
        Volatile.Write(ref _decoderFailureKind, 3);
    }

    public void ReturnIncompatibleCompositionFromDecoder()
    {
        Volatile.Write(ref _decoderFailureKind, 4);
    }

    public ICharacterComposition DeserializePersistedComposition(string json)
    {
        Interlocked.Increment(ref _persistedDecodeCount);
        switch (Volatile.Read(ref _decoderFailureKind))
        {
            case 1:
                throw new ArgumentException("Injected test decoder argument failure.");
            case 2:
                throw new InvalidOperationException("Injected test decoder failure.");
            case 3:
                return null!;
            case 4:
                return _inner.CompositionType == typeof(Starlights.RuleSets.TEST.TestCharacterComposition)
                    ? new Ruleset().Initialize(new("srd-5.2.1", "0.2.0", "srd521:character:default"))
                    : new Starlights.RuleSets.TEST.TestCharacterComposition("initialized-by-test");
            default:
                return (_inner as IPersistedCharacterCompositionDecoder
                    ?? throw new InvalidOperationException("The wrapped Ruleset does not decode persisted compositions."))
                    .DeserializePersistedComposition(json);
        }
    }

    public void Validate(ICharacterComposition composition)
    {
        ThrowConfiguredValidationFailure();
        _inner.Validate(composition);
    }

    public void Validate(CharacterContentBinding content, ICharacterComposition composition)
    {
        ThrowConfiguredValidationFailure();
        if (_inner is IContentBoundCharacterCompositionValidator validator)
        {
            validator.Validate(content, composition);
            return;
        }

        _inner.Validate(composition);
    }

    private void ThrowConfiguredValidationFailure()
    {
        switch (Volatile.Read(ref _validationFailureKind))
        {
            case 1:
                throw new ArgumentException("Injected test Ruleset argument failure.");
            case 2:
                throw new InvalidOperationException("Injected test Ruleset validation failure.");
        }
    }
}
